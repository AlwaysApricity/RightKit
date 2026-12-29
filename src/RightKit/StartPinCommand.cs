using System.Runtime.InteropServices;

namespace RightKit;

internal static partial class ClassicShellMenu
{
    // Windows can offer the Start command only on the first enumeration.
    // Keep that exact context and menu alive, just for this selection.
    private sealed record StartPinCommand(IContextMenu Context, Slot Entry, string Verb) : IDisposable
    {
        internal static bool Recognizes(string verb) =>
            verb.Equals("PinToStartScreen", StringComparison.OrdinalIgnoreCase) ||
            verb.Equals("UnpinFromStartScreen", StringComparison.OrdinalIgnoreCase);

        internal static StartPinCommand? Find(IContextMenu context, nint menu, uint count)
        {
            int length = GetMenuItemCount(menu);
            if (length is <= 0 or > 1024 || count == 0) return null;
            StartPinCommand? result = null;
            for (int i = 0; i < length; i++)
            {
                if (!ReadInfo(menu, i, out var item)) return null;
                if ((item.Type & 0x800) != 0 || item.Submenu != 0 || item.Id < First ||
                    item.Id > Last || item.Id - First >= count) continue;
                string verb = ShellSession.Verb(context, item.Id);
                if (!Recognizes(verb)) continue;
                // Ambiguous, disabled or unnamed verbs are never substituted.
                string caption = Caption(menu, i);
                if (result != null || (item.State & 3) != 0 || Clean(caption).Length == 0) return null;
                result = new(context, new(menu, i, item.Id, 0, caption, null), verb);
            }
            return result;
        }

        public void Dispose()
        {
            DestroyMenu(Entry.Menu);
            Marshal.ReleaseComObject(Context);
        }
    }

    private sealed partial class ShellSession
    {
        private StartPinCommand? startPin;

        internal NativeNode[] SupplementStartPin(NativeNode[] nodes, StartPinCommand pin)
        {
            string name = Clean(pin.Entry.Caption);
            if (serial >= 4096 || nodes.Length >= 1024 ||
                nodes.Any(n => StartPinCommand.Recognizes(n.Verb) || n.Name == name) ||
                !Current(pin.Entry) || Verb(pin.Context, pin.Entry.Id) != pin.Verb ||
                !ReadInfo(pin.Entry.Menu, pin.Entry.Index, out var item)) return nodes;

            startPin = pin;
            entries.Add(++serial, pin.Entry);
            var result = nodes.ToList();
            int index = result.FindIndex(n => n.Verb.Equals("pintohome", StringComparison.OrdinalIgnoreCase) ||
                n.Verb.Equals("unpinfromhome", StringComparison.OrdinalIgnoreCase));
            result.Insert(index >= 0 ? index + 1 : result.Count,
                new(serial, name, pin.Verb, Checked: (item.State & 8) != 0, Icon: MenuIcon(item.Bitmap)));
            return [.. result];
        }
    }
}
