using RightKit.Core;
using System.Runtime.InteropServices;

namespace RightKit;

/// <summary>One temporary edit to a caller-identified classic popup. No command is invoked.</summary>
internal static class NativePopupEditor
{
    private const int ByPosition = 0x400, StringOnly = 0x40, All = 0x1ef;
    private const int Highlight = 0x80, MaxRows = 256, Characters = 1024;

    [StructLayout(LayoutKind.Sequential)]
    private struct Info
    {
        public int Size, Mask, Type, State, Id;
        public nint Submenu, Checked, Unchecked, Data, Text;
        public int Length;
        public nint Bitmap;
    }

    private readonly record struct Row(int Type, int State, int Id, nint Submenu,
        nint Checked, nint Unchecked, nint Data, nint Bitmap, string Caption)
    {
        // Never copy an owner-drawn, separator, callback bitmap or column break.
        public bool TextOnly => (Type & ~0x200 /* MFT_RADIOCHECK */) == 0 &&
            Caption.Length is > 0 and < Characters - 1;
        public bool Movable => TextOnly && Bitmap != -1;
        public bool Transferable => Movable && Bitmap == 0 && Checked == 0 && Unchecked == 0;
        public bool PlainSeparator => Type == 0x800 && Submenu == 0 && Data == 0 &&
            Bitmap == 0 && Checked == 0 && Unchecked == 0 && Caption.Length == 0;
        public Row WithoutImages => this with { Bitmap = 0, Checked = 0, Unchecked = 0 };
    }

    // Explicit live preview only. Observe flags, never use a bitmap handle
    // owned by Explorer. Owner-drawn rows may paint an icon themselves.
    internal static (int State, bool Separator, bool Submenu, bool? Image)? PreviewInfo(nint menu, int index)
    {
        var info = new Info { Size = Marshal.SizeOf<Info>(), Mask = 0x18d }; // type, bitmap, checks, submenu, state
        if (!GetMenuItemInfoW(menu, index, true, ref info)) return null;
        bool? visible = (info.Type & 0x100) != 0 ? null :
            info.Bitmap != 0 || ((info.State & 8) != 0 ? info.Checked : info.Unchecked) != 0;
        return (info.State, (info.Type & 0x800) != 0, info.Submenu != 0, visible);
    }

    private static bool Read(nint menu, int index, nint buffer, out Row row, bool rejectHighlight = false)
    {
        row = default;
        var info = new Info { Size = Marshal.SizeOf<Info>(), Mask = All, Text = buffer, Length = Characters };
        if (!GetMenuItemInfoW(menu, index, true, ref info) || (info.Text != buffer && info.Length > 0) ||
            info.Length is < 0 or >= Characters || rejectHighlight && (info.State & Highlight) != 0) return false;
        string text = info.Length == 0 ? "" : Marshal.PtrToStringUni(buffer, info.Length)!;
        row = new(info.Type, info.State & ~Highlight, info.Id, info.Submenu, info.Checked,
            info.Unchecked, info.Data, info.Bitmap, text);
        return true;
    }

    private static bool Write(nint menu, int index, Row row, bool rename = false)
    {
        var info = new Info
        {
            Size = Marshal.SizeOf<Info>(), Mask = rename ? StringOnly : All, Type = row.Type,
            State = row.State, Id = row.Id, Submenu = row.Submenu, Checked = row.Checked,
            Unchecked = row.Unchecked, Data = row.Data, Bitmap = row.Bitmap,
            Text = Marshal.StringToHGlobalUni(row.Caption), Length = row.Caption.Length
        };
        try
        {
            // Setting MIIM_SUBMENU over an existing submenu can destroy its handle.
            return rename ? SetMenuItemInfoW(menu, index, true, ref info)
                : InsertMenuItemW(menu, index, true, ref info);
        }
        finally { Marshal.FreeHGlobal(info.Text); }
    }

    // Shift a contiguous run by one. Insert first, then detach (never delete)
    // the displaced item. Intervening separators and owner-draw slots stay put.
    private readonly record struct Shift(int Start, int End, Row Original, Row Incoming)
    {
        public Shift Reverse => new(End, Start, Incoming, Original);

        public bool Perform(nint menu, int count, nint buffer) => Perform(menu, count, buffer, out _);

        public bool Perform(nint menu, int count, nint buffer, out Row inserted, bool rejectHighlight = false)
        {
            inserted = Incoming;
            if (GetMenuItemCount(menu) != count || !Read(menu, Start, buffer, out var item, rejectHighlight) ||
                item != Original || (Incoming.Submenu != 0 && !IsMenu(Incoming.Submenu))) return false;
            if (Start == End && Original.Submenu != 0 && Original.Submenu == Incoming.Submenu)
                return Write(menu, Start, Incoming, rename: true);
            int insert = Start < End ? End + 1 : End;
            int detach = insert <= Start ? Start + 1 : Start;
            if (!Write(menu, insert, inserted))
            {
                // The owner may reuse the menu after tracking. An external
                // bitmap can be read but not re-inserted by this process.
                if (inserted == inserted.WithoutImages || GetMenuItemCount(menu) != count) return false;
                inserted = inserted.WithoutImages;
                if (!Write(menu, insert, inserted)) return false;
            }
            if (GetMenuItemCount(menu) == count + 1 &&
                Read(menu, insert, buffer, out item, rejectHighlight) && item == inserted &&
                Read(menu, detach, buffer, out item, rejectHighlight) &&
                item == Original && RemoveMenu(menu, detach, ByPosition)) return true;
            if (GetMenuItemCount(menu) == count + 1 && Read(menu, insert, buffer, out item) &&
                item == inserted) RemoveMenu(menu, insert, ByPosition);
            return false;
        }
    }

    // Never change positions if the owner dispatches by index rather than ID.
    private static bool DispatchById(nint menu)
    {
        var style = new MenuInfo { Size = Marshal.SizeOf<MenuInfo>(), Mask = 0x10 /* MIM_STYLE */ };
        return GetMenuInfo(menu, ref style) && (style.Style & 0x08000000 /* MNS_NOTIFYBYPOS */) == 0;
    }

    // A provider may emit several leaves with one registration. Verify the
    // individual label and command ID on this popup, never on a previous one.
    internal static IDisposable? EditLeaf(nint menu, string original, string rename, bool hide)
    {
        int count = GetMenuItemCount(menu);
        if (count is < 1 or > MaxRows || !DispatchById(menu) ||
            !ClassicPopupRule.TextAllowed(original, 256) || original.Length == 0 ||
            !ClassicPopupRule.TextAllowed(rename, 256) || !hide && (rename.Length == 0 || rename == original)) return null;
        nint buffer = Marshal.AllocHGlobal(Characters * 2);
        try
        {
            var rows = new Row[count];
            int index = -1;
            bool Boundary(int i) => (uint)i >= count || (rows[i].Type & 0x800) != 0;
            for (int i = 0; i < count; i++)
            {
                if (!Read(menu, i, buffer, out rows[i], rejectHighlight: true)) return null;
                var label = ClassicPopupRule.Normalize(rows[i].Caption);
                if (original.Equals(label, StringComparison.OrdinalIgnoreCase))
                {
                    if (index >= 0) return null;
                    index = i;
                }
                else if (!hide && rename.Equals(label, StringComparison.OrdinalIgnoreCase)) return null;
            }
            if (index < 0) return null;
            var source = rows[index];
            if (!source.Movable || source.Submenu != 0 || source.Type != 0 || source.State != 0 ||
                source.Id is <= 0 or >= 0xffff) return null;
            for (int i = 0; i < count; i++)
                if (i != index && rows[i].Submenu == 0 && (rows[i].Id & 0xffff) == source.Id) return null;

            int divider = -1;
            if (hide)
            {
                // Only remove the divider orphaned by the last leaf in a
                // section. Never remove a custom, owner-drawn separator.
                if (Boundary(index - 1) && Boundary(index + 1))
                {
                    if (index + 1 < count && rows[index + 1].PlainSeparator) divider = index + 1;
                    else if (index > 0 && rows[index - 1].PlainSeparator) divider = index - 1;
                    else return null;
                    // Reject a malformed target section, but tolerate unrelated
                    // owner-provided dividers elsewhere on the popup.
                    if (Boundary(Math.Min(index, divider) - 1) && Boundary(Math.Max(index, divider) + 1)) return null;
                }
            }
            else
            {
                int tab = source.Caption.IndexOf('\t');
                rows[index] = source with { Caption = Escape(rename) + (tab < 0 ? "" : source.Caption[tab..]) };
                if (!rows[index].TextOnly) return null;
            }

            var edit = new LeafEdit(menu, rows, index, source, hide);
            if (GetMenuItemCount(menu) != count || !DispatchById(menu) ||
                !Read(menu, index, buffer, out var current, rejectHighlight: true) || current != source) return null;
            if (hide ? !RemoveMenu(menu, index, ByPosition) : !Write(menu, index, rows[index], rename: true)) return null;
            if ((divider >= 0 && !edit.RemoveDivider(divider, buffer)) || !edit.Matches(buffer, rejectHighlight: true))
            {
                edit.Dispose();
                return null;
            }
            return edit;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private sealed class LeafEdit(nint menu, Row[] rows, int index, Row source, bool hidden) : IDisposable
    {
        private int divider = -1, disposed;

        public bool RemoveDivider(int position, nint buffer)
        {
            int slot = position > index ? position - 1 : position;
            if (GetMenuItemCount(menu) != rows.Length - 1 ||
                !Read(menu, slot, buffer, out var row, rejectHighlight: true) || row != rows[position] ||
                !RemoveMenu(menu, slot, ByPosition)) return false;
            divider = position;
            return true;
        }

        public bool Matches(nint buffer, bool rejectHighlight = false) =>
            MatchesSnapshot(menu, buffer, rows, divider, hidden ? index : -1, rejectHighlight);

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            nint buffer = Marshal.AllocHGlobal(Characters * 2);
            try
            {
                if (!Matches(buffer)) return;
                if (!hidden)
                {
                    Write(menu, index, source, rename: true);
                    return;
                }
                int slot = divider >= 0 && divider < index ? index - 1 : index;
                // Restore the actual command first. Explorer may refuse to
                // reinsert a bitmap that belongs to the other process.
                if (!Write(menu, slot, source) &&
                    (source == source.WithoutImages || !Matches(buffer) || !Write(menu, slot, source.WithoutImages))) return;
                if (divider >= 0 && MatchesSnapshot(menu, buffer, rows, divider))
                    Write(menu, divider, rows[divider]);
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
    }

    private static bool MatchesSnapshot(nint menu, nint buffer, Row[] rows,
        int divider, int leaf = -1, bool rejectHighlight = false)
    {
        // Same-sized owner replacements must not be undone. A later edit in
        // the same stack may have had to restore a row without its bitmap.
        int count = rows.Length - (divider >= 0 ? 1 : 0) - (leaf >= 0 ? 1 : 0);
        if (!DispatchById(menu) || GetMenuItemCount(menu) != count) return false;
        for (int i = 0, slot = 0; i < rows.Length; i++)
        {
            if (i == divider || i == leaf) continue;
            if (!Read(menu, slot++, buffer, out var item, rejectHighlight) ||
                item != rows[i] && item != rows[i].WithoutImages) return false;
        }
        return GetMenuItemCount(menu) == count;
    }

    // Retain captions for this popup only. No selection query is needed for
    // missing, ambiguous or already adjacent pairs, or after the user hovers.
    internal sealed class OrderProbe(nint menu, string[] captions, string[] labels, int[] ids, int selectionLimit)
    {
        internal string[] Captions { get; private set; } = captions;
        internal string[] Labels { get; private set; } = labels;
        internal int SelectionLimit => selectionLimit;
        internal bool Matches(nint handle, int index, string text, int id) =>
            handle == menu && Captions[index] == text && ids[index] == id;

        // USER32 has accepted the move and the exact post-edit rows have
        // been checked. The next rule can reuse this popup's lookup data.
        internal void Advance(int from, int to, bool divider)
        {
            T[] Move<T>(T[] values)
            {
                T item = values[from];
                if (from < to) Array.Copy(values, from + 1, values, from, to - from);
                else Array.Copy(values, to, values, to + 1, from - to);
                values[to] = item;
                if (divider)
                {
                    Array.Copy(values, from + 1, values, from, values.Length - from - 1);
                    Array.Resize(ref values, values.Length - 1);
                }
                return values;
            }
            Labels = Move(Labels);
            Captions = Move(Captions);
            ids = Move(ids);
        }
    }

    internal static string OrderLabel(string caption, IReadOnlyDictionary<string, string>? aliases)
    {
        string text = ClassicPopupRule.Normalize(caption);
        // Only undo aliases applied to this popup. An alias that happens
        // to read "Code" must never take the place of a missing Code verb.
        if (aliases is { Count: > 0 } && aliases.TryGetValue(text, out var original))
            return ClassicLeaf.Identify(original) is { } owner ? ClassicLeaf.Caption(owner) : "";
        return ClassicLeaf.Identify(text) is { } id ? ClassicLeaf.Caption(id) : text;
    }

    internal static OrderProbe? ProbeOrders(nint menu, IReadOnlyList<ClassicOrder> orders,
        IReadOnlyDictionary<string, string>? aliases = null)
    {
        if (orders.Count == 0) return null;
        int count = GetMenuItemCount(menu);
        if (count is < 2 or > 128 || !DispatchById(menu)) return null;
        var captions = new string[count];
        var labels = new string[count];
        var ids = new int[count];
        nint buffer = Marshal.AllocHGlobal(Characters * 2);
        try
        {
            for (int i = 0; i < count; ++i)
            {
                if (!Read(menu, i, buffer, out var row, rejectHighlight: true) ||
                    row.Caption.Length == 0 && (row.Type & 0x800) == 0) return null;
                captions[i] = row.Caption;
                labels[i] = OrderLabel(row.Caption, aliases);
                ids[i] = row.Id;
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }

        int limit = 0;
        for (int i = 0; i < orders.Count; i++)
        {
            var rule = orders[i];
            if (!rule.Locate(labels, out int from, out int to) || from == to) continue;
            if (rule.Scene is Scene.Multi or Scene.Mixed)
            {
                limit = MenuTarget.MaxSelection;
                break;
            }
            limit = 1;
        }
        return limit == 0 || count != GetMenuItemCount(menu) ? null : new(menu, captions, labels, ids, limit);
    }

    // The caller has verified the Explorer window and command provider. Bind
    // that decision to this exact popup, including both raw accelerator strings.
    internal static IDisposable? MoveCommand(nint menu, int sourceIndex, int anchorIndex,
        string expectedCaption, string expectedAnchor, bool afterAnchor, bool anchorSubmenu = false,
        OrderProbe? probe = null)
    {
        int count = GetMenuItemCount(menu);
        if (count is < 2 or > MaxRows || (uint)sourceIndex >= count || (uint)anchorIndex >= count ||
            sourceIndex == anchorIndex || probe != null && probe.Captions.Length != count || !DispatchById(menu)) return null;
        int destinationIndex = ClassicOrder.Destination(sourceIndex, anchorIndex, afterAnchor);
        if (sourceIndex == destinationIndex) return null;
        nint buffer = Marshal.AllocHGlobal(Characters * 2);
        Edit? pending = null;
        try
        {
            var rows = new Row[count];
            for (int i = 0; i < count; i++)
                if (!Read(menu, i, buffer, out rows[i], rejectHighlight: true) ||
                    probe != null && !probe.Matches(menu, i, rows[i].Caption, rows[i].Id)) return null;
            var source = rows[sourceIndex];
            var target = rows[anchorIndex];
            if (source.Caption != expectedCaption || target.Caption != expectedAnchor ||
                source.Submenu != 0 || !source.Movable || source.State != 0 || source.Type != 0 ||
                source.Id is <= 0 or >= 0xffff || !target.TextOnly || (target.State & 3) != 0 ||
                (target.Submenu != 0) != anchorSubmenu ||
                target.Submenu != 0 && !IsMenu(target.Submenu)) return null;

            string from = ClassicPopupRule.Normalize(source.Caption);
            string to = ClassicPopupRule.Normalize(target.Caption);
            if (from.Length == 0 || to.Length == 0) return null;
            bool leafTarget = ClassicLeaf.Identify(probe?.Labels[anchorIndex] ?? to) != null;
            if (leafTarget && (!target.Movable || target.Submenu != 0 || target.Type != 0 || target.State != 0 ||
                target.Id is <= 0 or >= 0xffff)) return null;
            for (int i = 0; i < count; i++)
            {
                var row = rows[i];
                if (i != sourceIndex && row.Submenu == 0 && (row.Id & 0xffff) == source.Id) return null;
                if (leafTarget && i != anchorIndex && row.Submenu == 0 && (row.Id & 0xffff) == target.Id) return null;
                // An alias is canonicalized only for matching the saved
                // rule. Check actual visible captions for ambiguity here.
                string label = ClassicPopupRule.Normalize(row.Caption);
                if (i != sourceIndex && from.Equals(label, StringComparison.OrdinalIgnoreCase) ||
                    i != anchorIndex && to.Equals(label, StringComparison.OrdinalIgnoreCase)) return null;
            }

            var shifts = new List<Shift> { new(sourceIndex, destinationIndex, source, source) };
            int direction = Math.Sign(destinationIndex - sourceIndex);
            int before = sourceIndex - direction, after = sourceIndex + direction;
            // An emptied section would leave two dividers or a leading/trailing
            // divider. Don't carry it between the command and its anchor.
            bool isolated = ((uint)before >= count || (rows[before].Type & 0x800) != 0) &&
                (rows[after].Type & 0x800) != 0;
            if (isolated && !rows[after].PlainSeparator) return null;
            if (!Read(menu, anchorIndex, buffer, out var current, rejectHighlight: true) ||
                current != target || !DispatchById(menu)) return null;
            pending = new Edit(menu, count, shifts, source, rows);
            if (!pending.Commit(buffer) || isolated && !pending.RemoveEmptyDivider(sourceIndex, buffer)) return null;
            probe?.Advance(sourceIndex, destinationIndex, isolated);
            var applied = pending;
            pending = null;
            return applied;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
            pending?.Dispose();
        }
    }

    internal static IDisposable? Apply(nint menu, int sourceIndex, int destinationIndex, string name, string groupName,
        string? expectedCaption = null, nint expectedSubmenu = 0, bool transient = false)
    {
        int count = GetMenuItemCount(menu);
        if (count is <= 0 or > MaxRows || (uint)sourceIndex >= count || (uint)destinationIndex >= count ||
            !ValidLabel(name) || !ValidLabel(groupName)) return null;
        nint buffer = Marshal.AllocHGlobal(Characters * 2);
        Edit? pending = null;
        try
        {
            bool renameOnly = sourceIndex == destinationIndex && groupName.Length == 0;
            if (transient && !renameOnly && !DispatchById(menu)) return null;
            if (!Read(menu, sourceIndex, buffer, out var source) || (renameOnly ? !source.TextOnly : !source.Movable) ||
                (source.State & 3) != 0 ||
                source.Submenu == 0 || !IsMenu(source.Submenu) || source.Submenu == menu ||
                (expectedCaption != null && source.Caption != expectedCaption) ||
                (expectedSubmenu != 0 && source.Submenu != expectedSubmenu)) return null;

            var shifts = new List<Shift>();
            int direction = sourceIndex <= destinationIndex ? 1 : -1;
            int start = sourceIndex, end = sourceIndex;
            Row first = source;
            // A bitmap belongs to the process that created it. Do not detach
            // a neighbour if the inverse operation could require that handle.
            // On a transient Explorer popup move only the provider itself.
            if (transient && !renameOnly)
            {
                // Some extensions use checkmark bitmaps to draw their logo.
                // Never discard a real checkbox or radio state.
                if ((source.State & 8) != 0 || source.Type != 0 ||
                    !Read(menu, destinationIndex, buffer, out var destination) || !destination.TextOnly)
                    return null;
                end = destinationIndex;
                // Moving the only item between two separators (or at an
                // edge) would leave a blank stripe. Move one plain divider
                // with it, without re-inserting any neighbouring commands.
                bool edge = sourceIndex - direction < 0 || sourceIndex - direction >= count;
                if (Math.Abs(sourceIndex - destinationIndex) > 1 &&
                    (edge || Read(menu, sourceIndex - direction, buffer, out var other) && other.PlainSeparator) &&
                    Read(menu, sourceIndex + direction, buffer, out var line) && line.PlainSeparator)
                    shifts.Add(new(sourceIndex, destinationIndex - direction, line, line));
            }
            for (int i = sourceIndex; !transient && i != destinationIndex;)
            {
                i += direction;
                if (!Read(menu, i, buffer, out var next) || next.Submenu == source.Submenu) return null;
                if (!next.Movable)
                {
                    if (i == destinationIndex) return null;
                    continue;
                }
                if (i != end + direction)
                {
                    shifts.Add(new(start, end, first, next));
                    first = next;
                    start = i;
                }
                end = i;
            }

            var changed = source;
            // An external bitmap cannot be inserted into the temporary group.
            if (transient && !renameOnly) changed = changed.WithoutImages;
            if (name.Length > 0)
            {
                int tab = source.Caption.IndexOf('\t');
                string suffix = tab < 0 ? "" : source.Caption[tab..];
                changed = changed with { Caption = Escape(name) + suffix };
                if (!changed.TextOnly) return null;
            }
            if (!transient && !renameOnly && (!source.Transferable ||
                shifts.Any(s => !s.Original.Transferable || !s.Incoming.Transferable))) return null;
            pending = new Edit(menu, count, shifts, source);
            if (groupName.Length > 0)
            {
                if (!pending.Wrap(changed)) return null;
                changed = new(0, 0, -1, pending.Wrapper, 0, 0, 0, 0, Escape(groupName));
            }
            shifts.Add(new(start, end, first, changed));
            // Detach the provider only on the last step. If a peer vanished,
            // it is still accessible in its original slot during rollback.
            shifts.Reverse();
            if (!pending.Commit(buffer)) return null;
            var applied = pending;
            pending = null;
            return applied;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
            pending?.Dispose();
        }
    }

    private static bool ValidLabel(string text) => text is { Length: <= 256 } &&
        (text.Length == 0 || !string.IsNullOrWhiteSpace(text) && !text.Any(char.IsControl));
    private static string Escape(string text) => text.Trim().Replace("&", "&&");

    private sealed class Edit(nint menu, int count, List<Shift> shifts, Row source, Row[]? commandRows = null) : IDisposable
    {
        private int completed, disposed, removedDivider = -1;
        public nint Wrapper { get; private set; }

        public bool Wrap(Row child)
        {
            Wrapper = CreatePopupMenu();
            if (Wrapper == 0) return false;
            if (Write(Wrapper, 0, child)) return true;
            DestroyMenu(Wrapper);
            Wrapper = 0;
            return false;
        }

        public bool Commit(nint buffer)
        {
            for (; completed < shifts.Count; completed++)
            {
                var shift = shifts[completed];
                if (!shift.Perform(menu, count, buffer, out var inserted, commandRows != null)) return false;
                if (commandRows == null) continue;
                // Keep the exact row accepted by USER32, even when a bitmap
                // belongs to Explorer and only the text fallback succeeded.
                shifts[completed] = shift with { Incoming = inserted };
                if (shift.Start < shift.End)
                    Array.Copy(commandRows, shift.Start + 1, commandRows, shift.Start, shift.End - shift.Start);
                else
                    Array.Copy(commandRows, shift.End, commandRows, shift.End + 1, shift.Start - shift.End);
                commandRows[shift.End] = inserted;
            }
            return CanRestore(buffer);
        }

        public bool RemoveEmptyDivider(int index, nint buffer)
        {
            if (commandRows == null || !Read(menu, index, buffer, out var row, rejectHighlight: true) ||
                !row.PlainSeparator || row != commandRows[index] || GetMenuItemCount(menu) != count ||
                !RemoveMenu(menu, index, ByPosition)) return false;
            removedDivider = index;
            return true;
        }

        private bool CanRestore(nint buffer)
        {
            if (commandRows != null)
                return MatchesSnapshot(menu, buffer, commandRows, removedDivider);
            if (GetMenuItemCount(menu) != count) return false;
            for (int i = 0; i < completed; i++)
            {
                var shift = shifts[i];
                if (!Read(menu, shift.End, buffer, out var item) || item != shift.Incoming ||
                    (shift.Original.Submenu != 0 && !IsMenu(shift.Original.Submenu))) return false;
            }
            return true;
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            nint buffer = Marshal.AllocHGlobal(Characters * 2);
            try
            {
                // The owner may already have destroyed the entire tree or
                // started preparing a different menu. Never use IDs alone.
                bool restored = completed > 0 && CanRestore(buffer);
                if (restored && removedDivider >= 0)
                    restored = Write(menu, removedDivider, commandRows![removedDivider]);
                if (restored)
                {
                    for (int i = completed - 1; i >= 0; i--)
                    {
                        var undo = shifts[i].Reverse;
                        if (commandRows != null && undo.Original != undo.Original.WithoutImages &&
                            Read(menu, undo.Start, buffer, out var effective) && effective == undo.Original.WithoutImages)
                            undo = undo with { Original = effective };
                        if (undo.Perform(menu, count, buffer)) continue;
                        restored = false;
                        break;
                    }
                }
                if (Wrapper != 0 && (GetMenuItemCount(Wrapper) != 1 ||
                    GetSubMenu(Wrapper, 0) != source.Submenu)) return;
                if (!restored && commandRows == null && shifts.Count > 0 && (completed > 0 || Wrapper != 0))
                {
                    int length = GetMenuItemCount(menu);
                    if (length > MaxRows) return;
                    var prior = shifts[0].Incoming;
                    for (int i = 0; i < length; i++)
                    {
                        if (GetSubMenu(menu, i) != prior.Submenu) continue;
                        // The owner changed its menu. Only unwrap or rename
                        // the matching provider, leaving other rows intact.
                        if (!new Shift(i, i, prior, source).Perform(menu, length, buffer)) return;
                        break;
                    }
                }
                // DestroyMenu is recursive. Detach the borrowed child first.
                if (Wrapper != 0 && RemoveMenu(Wrapper, 0, ByPosition)) DestroyMenu(Wrapper);
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MenuInfo
    {
        public int Size, Mask, Style, MaxHeight;
        public nint Background;
        public int HelpId;
        public nint Data;
    }
    [DllImport("user32.dll")] private static extern bool GetMenuInfo(nint menu, ref MenuInfo info);
    [DllImport("user32.dll")] private static extern nint CreatePopupMenu();
    [DllImport("user32.dll")] private static extern bool DestroyMenu(nint menu);
    [DllImport("user32.dll")] private static extern bool IsMenu(nint menu);
    [DllImport("user32.dll")] private static extern int GetMenuItemCount(nint menu);
    [DllImport("user32.dll")] private static extern nint GetSubMenu(nint menu, int index);
    [DllImport("user32.dll")] private static extern bool RemoveMenu(nint menu, int index, int flags);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern bool GetMenuItemInfoW(nint menu, int index, bool byPosition, ref Info info);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern bool SetMenuItemInfoW(nint menu, int index, bool byPosition, ref Info info);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern bool InsertMenuItemW(nint menu, int index, bool byPosition, ref Info info);
}
