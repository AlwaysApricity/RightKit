using RightKit.Core;
using System.Text;
using System.Xml;

namespace RightKit.Tests;

public static class ModernTests
{
    public static void Run()
    {
        // Real manifests can mix schemas, prefixes, case and multiple declarations.
        const string manifest = """
            <Package xmlns:d="http://schemas.microsoft.com/appx/manifest/desktop/windows10/4"
                     xmlns:modern="http://schemas.microsoft.com/appx/manifest/desktop/windows10/10"
                     xmlns:c="http://schemas.microsoft.com/appx/manifest/com/windows10">
              <VisualElements DisplayName="Example command"/>
              <d:Extension Category="windows.fileExplorerContextMenus">
                <d:FileExplorerContextMenus>
                  <d:ItemType Type="Directory"><d:Verb Id="FolderCmd" Clsid="aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee" /></d:ItemType>
                  <d:ItemType Type="Directory\Background"><d:Verb Id="BackgroundCmd" Clsid="{AAAAAAAA-BBBB-CCCC-DDDD-EEEEEEEEEEEE}" /></d:ItemType>
                  <d:ItemType Type="*"><d:Verb Id="Generic" Clsid="11111111-1111-1111-1111-111111111111" /></d:ItemType>
                  <d:ItemType Type="*"><d:Verb Id="Invalid" Clsid="bad" /></d:ItemType>
                </d:FileExplorerContextMenus>
              </d:Extension>
              <d:Extension Category="windows.fileExplorerContextMenus">
                <d:FileExplorerContextMenus>
                  <modern:ItemType Type="Drive"><modern:Verb Id="ForDrive" Clsid="aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee" /></modern:ItemType>
                  <modern:ItemType Type=".PDF"><modern:Verb Id="ForPDF" Clsid="aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee" /></modern:ItemType>
                  <modern:ItemType Type="DesktopBackground"><modern:Verb Id="Desktop" Clsid="11111111-1111-1111-1111-111111111111" /></modern:ItemType>
                </d:FileExplorerContextMenus>
              </d:Extension>
              <c:Extension Category="windows.comServer">
                <c:ComServer><c:SurrogateServer><c:Class Id="aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee" Path="Menu.dll" /></c:SurrogateServer></c:ComServer>
              </c:Extension>
            </Package>
            """;
        var rows = Parse(manifest);
        Check(rows.Count == 2);
        var shared = rows.Single(x => x.Verified);
        Check(shared.Clsid == "{AAAAAAAA-BBBB-CCCC-DDDD-EEEEEEEEEEEE}");
        Check(shared.AppLabel == "Example command" && shared.Icon == "Menu.dll");
        Check(shared.Locations.Length == 4);
        Check(shared.Matches(Scene.Background, "") && shared.Matches(Scene.Desktop, ""));
        Check(!shared.Locations.Contains(nameof(Scene.Desktop)) && !shared.Accepts([nameof(Scene.Desktop)]));
        Check(shared.AffectedLocations().Contains(nameof(Scene.Desktop)));
        var unknownOwner = shared with { Verified = false };
        Check(!unknownOwner.Matches(Scene.Desktop, "") && !unknownOwner.AffectedLocations().Contains(nameof(Scene.Desktop)));
        var both = shared with { Locations = [nameof(Scene.Background), nameof(Scene.Desktop)] };
        Check(both.AffectedLocations().Length == 2);
        foreach (var scene in new[] { Scene.Desktop, Scene.Background })
        {
            Check(ModernMenus.Candidates(scene, [@"C:\"]).Length == 0);
            Check(!ModernMenus.Confirm([new(shared.Clsid, "Test")], scene, [@"C:\"]).Any());
        }
        Check(shared.Matches(Scene.Drive, "") && shared.Matches(Scene.Folder, ""));
        Check(shared.Matches(Scene.Extension, "pDf") && !shared.Matches(Scene.Extension, ".png"));
        Check(shared.Matches(Scene.Mixed, ".PDF") && !shared.Matches(Scene.Mixed, ".txt"));
        Check(shared.Matches(Scene.Mixed, "") && shared.Matches(Scene.Multi, ""));
        Check(!shared.Matches(Scene.Multi, ".txt") && !shared.Matches(Scene.File, ""));
        Check(shared.AffectedLocations().Contains(nameof(Scene.Multi)));
        Check(shared.AffectedLocations().Contains(nameof(Scene.Mixed)));
        Check(!shared.AffectedLocations().Contains(nameof(Scene.Extension)));
        var unverified = rows.Single(x => !x.Verified);
        Check(unverified.Matches(Scene.Desktop, "") && unverified.Matches(Scene.File, ""));
        Check(!unverified.Matches(Scene.Background, ""));
        Check(unverified.Matches(Scene.Multi, "") && !unverified.Matches(Scene.Mixed, ""));
        Check(!Parse(manifest, "StartAllBack").Any(x => x.Verified));
        Check(!Parse(manifest.Replace("windows.comServer", "other")).Any(x => x.Verified));
        Check(!Parse(manifest.Replace("com/windows10", "com/windows10bogus")).Any(x => x.Verified));
        Check(!Parse(manifest.Replace("desktop/windows10/4", "desktop/windows10/4oops")).Any());
        Check(!Parse(manifest.Replace(".PDF", ".pdf;*.txt")).Any(x => x.Verified));
        Check(!Parse(manifest.Replace("Path=\"Menu.dll\"", "")).Any(x => x.Verified));
        MultipleClasses();
        SharedOwners(shared, unverified);
        DisabledOwners();
        Expect<XmlException>(() => Parse("<!DOCTYPE foo><foo/>"));
        Check(!ModernMenus.CanBlock("invalid"));
        Check(!ModernMenus.CanBlock(Guid.Empty.ToString()));
        Check(ModernMenus.IsPlainBlock(Microsoft.Win32.RegistryValueKind.String, ""));
        Check(!ModernMenus.IsPlainBlock(Microsoft.Win32.RegistryValueKind.String, "Managed by another tool"));
        Check(!ModernMenus.IsPlainBlock(Microsoft.Win32.RegistryValueKind.ExpandString, ""));
        Check(!ModernMenus.IsPlainBlock(Microsoft.Win32.RegistryValueKind.String, null));
        Check(Compatibility.Identify("StartAllBack 3.9.29", "") == "StartAllBack");
        Check(Compatibility.Identify("火绒安全软件", "北京火绒网络科技有限公司") == "Huorong");
        Check(Compatibility.Identify("Huorong Internet Security", "Huorong") == "Huorong");
        Check(Compatibility.Identify("火绒安全软件", "Example") == null);
        Check(Compatibility.Identify("火绒安全软件手册", "火绒") == null);
        Check(Compatibility.Identify("Coodesker", "Coodesker") == "Coodesker");
        Check(Compatibility.Identify("酷呆桌面", "www.coodesker.com") == "Coodesker");
        Check(Compatibility.Identify("kdesktopshellext", "Kingsoft") == null);
        Check(!Compatibility.IsMenuProvider(@"C:\WPS\kdesktopshellext.dll"));
        Check(Compatibility.IsMenuProvider(@"C:\Steam\Coodesker\Native-x64.dll"));
        Check(Compatibility.Identify("Open Shell", "") == "Open-Shell");
        Check(Compatibility.Identify("StartAllBackups", "") == null);
        Check(Compatibility.Identify("Shell", "Nilesoft") == "Nilesoft Shell");
        Check(Compatibility.Identify("Shell", "Unrelated") == null);
        Check(Compatibility.Identify("LynxMenu 1.0", "") == "LynxMenu");
        Check(Compatibility.Identify("ContextShell", "") == "ContextShell");
        Check(Compatibility.Identify("breeze-shell", "") == "Breeze Shell");
        Check(Compatibility.Identify("Breeze Shellfish", "") == null);
        foreach (var tool in new[] { "StartAllBack", "ContextShell", "LynxMenu", "BreezeShell" })
        {
            Check(Compatibility.IsMenuProvider($@"D:\Tools\{tool}\menu.dll"));
            Check(!Parse(manifest, tool).Any(x => x.Verified));
        }

        // This creates only an in-memory write plan for a fresh, unregistered ID.
        // No registry keys are created, changed or removed.
        var clsid = Guid.NewGuid();
        var entry = new MenuEntry
        {
            Id = "test", Name = "Example", Clsid = clsid.ToString("D"),
            Kind = EntryKind.Handler, Caps = Capability.Block
        };
        var write = ModernMenus.PlanBlock(entry, true).Single();
        var states = ModernMenus.ReadBlocks([write.Name, write.Name.ToLowerInvariant()]);
        Check(states.Count == 1 && states[write.Name] == (false, true));
        Check(write.Value == "" && write.Name == clsid.ToString("B").ToUpperInvariant());
        Check(write.Path == @"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked");
        Check(ModernMenus.PlanBlock(entry, false).Count == 0 && !ModernMenus.IsBlocked(entry.Clsid));
        Expect<InvalidOperationException>(() => ModernMenus.PlanBlock(entry with { Clsid = "unknown" }, true));
        Expect<InvalidOperationException>(() => ModernMenus.PlanBlock(entry with { Hidden = true }, false));
        Expect<InvalidOperationException>(() => ModernMenus.PlanBlock(entry with { Caps = Capability.None }, true));
        Expect<InvalidOperationException>(() => ModernMenus.PlanBlock(entry with { ExternalDisabled = true }, true));
    }

    private static void MultipleClasses()
    {
        // A single DLL may expose several independent switches with the same
        // verb name. Conversely one CLSID can have different IDs per location.
        const string xml = """
            <Package xmlns:d="http://schemas.microsoft.com/appx/manifest/desktop/windows10/4"
                     xmlns:m="http://schemas.microsoft.com/appx/manifest/desktop/windows10/5"
                     xmlns:c="http://schemas.microsoft.com/appx/manifest/com/windows10">
              <Applications>
                <Application><VisualElements DisplayName="Unrelated" /></Application>
                <Application>
                  <VisualElements DisplayName="Tools" />
                  <d:Extension Category="windows.fileExplorerContextMenus">
                    <d:FileExplorerContextMenus>
                      <m:ItemType Type=" * ">
                        <m:Verb Id="Open" Clsid="aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee" />
                        <m:Verb Id="Open" Clsid="11111111-1111-1111-1111-111111111111" />
                      </m:ItemType>
                      <m:ItemType Type="directory">
                        <m:Verb Id="OpenFolder" Clsid="{AAAAAAAA-BBBB-CCCC-DDDD-EEEEEEEEEEEE}" />
                        <m:Verb Id="Duplicate" Clsid="aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee" />
                      </m:ItemType>
                    </d:FileExplorerContextMenus>
                  </d:Extension>
                  <c:Extension Category="windows.comServer">
                    <c:ComServer><c:SurrogateServer>
                      <c:Class Id="aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee" Path="Commands.dll"/>
                      <c:Class Id="11111111-1111-1111-1111-111111111111" Path="Commands.dll"/>
                    </c:SurrogateServer></c:ComServer>
                  </c:Extension>
                </Application>
              </Applications>
            </Package>
            """;
        var rows = ModernMenus.MergeCommands(Parse(xml)).ToArray();
        Check(rows.Length == 2 && rows.All(x => x.Verified && x.AppLabel == "Tools"));
        var combined = rows.Single(x => x.Matches(Scene.Mixed, ""));
        Check(combined.Locations.Length == 2);
        Check(combined.AffectedLocations().ToHashSet().SetEquals(["File", "Folder", "Extension", "Multi", "Mixed"]));
        var duplicateClass = xml.Replace("</c:SurrogateServer>",
            """<c:Class Id="11111111-1111-1111-1111-111111111111" Path="Other.dll"/></c:SurrogateServer>""");
        Check(Parse(duplicateClass).Single(x => !x.Verified).Icon == "");
    }

    private static void SharedOwners(ModernMenus.RegisteredCommand left, ModernMenus.RegisteredCommand right)
    {
        var second = right with
        {
            Clsid = left.Clsid, Family = "Other", Title = "Second", Verified = true, Locations = ["Folder", "Drive", ".txt"]
        };
        var merged = ModernMenus.MergeCommands([left, second]).Single();
        Check(!merged.Verified && merged.Icon == "" && merged.PackageFullName == "");
        Check(merged.Family == "Other / TestFamily" && merged.Title == "Second / FolderCmd");
        Check(merged.Locations.Length == 5 && merged.Matches(Scene.Mixed, ".txt"));
        Check(ModernMenus.MergeCommands([second, left]).Single().Family == merged.Family);
        var disabled = second with { Verified = false, ExternalDisabled = true };
        Check(!ModernMenus.MergeCommands([disabled, left]).Single().ExternalDisabled);
    }

    private static void DisabledOwners()
    {
        const string package = "Test_2.0.0.0_x64__example";
        const string stale = "Test_1.0.0.0_x64__example";
        Check(ModernMenus.ClassifyOwnership(package, null, [package.ToUpperInvariant()], true) == (false, true));
        Check(ModernMenus.ClassifyOwnership(package, [package], [stale], true) == (true, false));
        Check(ModernMenus.ClassifyOwnership(package, [package], null, false) == (false, false));
        Check(ModernMenus.ClassifyOwnership(package, null, [package], false) == (false, false));
        Check(ModernMenus.ClassifyOwnership(package, null, [stale], true) == (false, false));
        Check(ModernMenus.ClassifyOwnership(package, null, [package, stale], true) == (false, false));
        Check(ModernMenus.ClassifyOwnership(package, null, null, true) == (false, false));
        Check(ModernMenus.ClassifyOwnership(package, [], [package], true) == (false, false));
        Check(ModernMenus.ClassifyOwnership(package, [stale], [package], true) == (false, false));
        Check(ModernMenus.ClassifyOwnership(package, [package, stale], [package], true) == (false, false));
    }

    private static IReadOnlyList<ModernMenus.RegisteredCommand> Parse(string xml, string package = "Test")
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return ModernMenus.ParseManifest(input, "TestFamily", package);
    }

    private static void Check(bool condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!condition) throw new Exception($"Modern menu test failed at line {line}.");
    }

    private static void Expect<T>(Action test) where T : Exception
    {
        try { test(); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}.");
    }
}
