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
        Check(shared.Matches(Scene.Background, "") && !shared.Matches(Scene.Desktop, ""));
        Check(shared.Matches(Scene.Drive, "") && shared.Matches(Scene.Folder, ""));
        Check(shared.Matches(Scene.Extension, "pDf") && !shared.Matches(Scene.Extension, ".png"));
        Check(shared.Matches(Scene.Mixed, ".PDF") && !shared.Matches(Scene.Mixed, ".txt"));
        var unverified = rows.Single(x => !x.Verified);
        Check(unverified.Matches(Scene.Desktop, "") && unverified.Matches(Scene.File, ""));
        Check(unverified.Matches(Scene.Multi, "") && !unverified.Matches(Scene.Mixed, ""));
        Check(!Parse(manifest, "StartAllBack").Any(x => x.Verified));
        Expect<XmlException>(() => Parse("<!DOCTYPE foo><foo/>"));
        Check(!ModernMenus.CanBlock("invalid"));
        Check(!ModernMenus.CanBlock(Guid.Empty.ToString()));
        Check(Compatibility.Identify("StartAllBack 3.9.29", "") == "StartAllBack");
        Check(Compatibility.Identify("Open Shell", "") == "Open-Shell");
        Check(Compatibility.Identify("StartAllBackups", "") == null);
        Check(Compatibility.Identify("Shell", "Nilesoft") == "Nilesoft Shell");
        Check(Compatibility.Identify("Shell", "Unrelated") == null);

        // This creates only an in-memory write plan for a fresh, unregistered ID.
        // No registry keys are created, changed or removed.
        var clsid = Guid.NewGuid();
        var entry = new MenuEntry
        {
            Id = "test", Name = "Example", Clsid = clsid.ToString("D"),
            Kind = EntryKind.Handler, Caps = Capability.Block
        };
        var write = ModernMenus.PlanBlock(entry, true).Single();
        Check(write.Value == "" && write.Name == clsid.ToString("B").ToUpperInvariant());
        Check(write.Path == @"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked");
        Check(ModernMenus.PlanBlock(entry, false).Count == 0 && !ModernMenus.IsBlocked(entry.Clsid));
        Expect<InvalidOperationException>(() => ModernMenus.PlanBlock(entry with { Clsid = "unknown" }, true));
        Expect<InvalidOperationException>(() => ModernMenus.PlanBlock(entry with { Hidden = true }, false));
        Expect<InvalidOperationException>(() => ModernMenus.PlanBlock(entry with { Caps = Capability.None }, true));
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
