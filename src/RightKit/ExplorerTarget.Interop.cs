using System.Runtime.InteropServices;
using System.Text;

namespace RightKit;

// The hit-test and Explorer's "Show more options" bridge share UIA. The unused
// slots retain the order of the system SDK's UIAutomationClient.h, ExDisp.h and
// ShObjIdl_core.h. No Office, WPF, or third-party automation runtime is needed.
internal sealed partial record ExplorerTarget
{
    // Let the registered folder verb use services from the original tab.
    // The verb is fixed by the internal token, never supplied by a layout.
    private static bool OpenWindow(ViewSource source, IServiceProvider provider)
    {
        nint site = Marshal.GetIUnknownForObject(provider);
        try
        {
            var info = new ExecuteInfo
            {
                Size = Marshal.SizeOf<ExecuteInfo>(),
                Mask = 0x08000000 | 0x400 | 0x100, // HINST_IS_SITE, FLAG_NO_UI, NOASYNC
                Site = site, Owner = source.Root, Show = 1, Path = source.Path,
                Verb = "opennewwindow"
            };
            return ShellExecuteExW(ref info);
        }
        finally { Marshal.Release(site); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ExecuteInfo
    {
        public int Size, Mask;
        public nint Owner;
        public string Verb, Path;
        public nint Parameters, Directory;
        public int Show;
        public nint Site, Pidl, Class, Key;
        public uint HotKey;
        public nint Icon, Process;
    }
    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern bool ShellExecuteExW(ref ExecuteInfo info);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetClassNameW(nint window, StringBuilder buffer, int capacity);
    [DllImport("user32.dll")] private static extern nint WindowFromPhysicalPoint(Point point);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32.dll")] private static extern bool IsChild(nint parent, nint child);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint FindWindowExW(nint parent, nint after, string className, string? title);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint id);
    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int SHGetNameFromIDList(nint pidl, uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name);
    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int SHGetIDListFromObject([MarshalAs(UnmanagedType.IUnknown)] object item, out nint pidl);
    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern nint ILFindLastID(nint pidl);

    [ComImport, Guid("FF48DBA4-60EF-4201-AA87-54103EEF594E")]
    private class AutomationClient { }

    [ComImport, Guid("30CBE57D-D9D0-452A-AB13-7AC5AC4825EE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomation
    {
        void CompareElements();
        void CompareRuntimeIds();
        void GetRootElement();
        IAutomationElement? ElementFromHandle(nint window);
        IAutomationElement? ElementFromPoint(Point point);
        void GetFocusedElement();
        void GetRootElementBuildCache();
        void ElementFromHandleBuildCache();
        void ElementFromPointBuildCache();
        void GetFocusedElementBuildCache();
        void CreateTreeWalker();
        IAutomationTreeWalker ControlViewWalker();
        void ContentViewWalker();
        void RawViewWalker();
        void RawViewCondition();
        void ControlViewCondition();
        void ContentViewCondition();
        void CreateCacheRequest();
        void CreateTrueCondition();
        void CreateFalseCondition();
        IAutomationCondition CreatePropertyCondition(int id, [MarshalAs(UnmanagedType.Struct)] object value);
    }

    [ComImport, Guid("352FFBA8-0973-437C-A61F-F64CAFD81DF9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAutomationCondition { }

    [ComImport, Guid("D22108AA-8AC5-49A5-837B-37BBB3D7591E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAutomationElement
    {
        void SetFocus();
        void GetRuntimeId();
        IAutomationElement? FindFirst(int scope, IAutomationCondition condition);
        void FindAll();
        void FindFirstBuildCache();
        void FindAllBuildCache();
        void BuildUpdatedCache();
        void GetCurrentPropertyValue();
        [return: MarshalAs(UnmanagedType.Struct)] object? Property(int propertyId, int ignoreDefaultValue);
        void GetCachedPropertyValue();
        void GetCachedPropertyValueEx();
        IAutomationInvoke? GetCurrentPatternAs(int patternId, in Guid iid);
    }

    [ComImport, Guid("FB377FBE-8EA6-46D5-9C73-6499642D3059"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAutomationInvoke
    {
        void Invoke();
    }

    [ComImport, Guid("4042C624-389C-4AFC-A630-9DF854A541FC"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAutomationTreeWalker
    {
        IAutomationElement? Parent(IAutomationElement child);
        IAutomationElement? FirstChild(IAutomationElement parent);
        IAutomationElement? LastChild(IAutomationElement parent);
    }

    [ComImport, Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")]
    private class ShellWindows { }

    [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface IShellWindows
    {
        int Count();
        [return: MarshalAs(UnmanagedType.IDispatch)] object? Item([MarshalAs(UnmanagedType.Struct)] object index);
        void NewEnum();
        void Register();
        void RegisterPending();
        void Revoke();
        void OnNavigate();
        void OnActivated();
        [return: MarshalAs(UnmanagedType.IDispatch)]
        object? FindWindowSW([In, MarshalAs(UnmanagedType.Struct)] ref object location,
            [In, MarshalAs(UnmanagedType.Struct)] ref object? root, int windowClass, out int hwnd, int options);
    }

    [ComImport, Guid("0002DF05-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    private interface IWebBrowserApp
    {
        [DispId(-515)] long Hwnd { get; }
    }

    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IServiceProvider
    {
        IShellBrowser QueryService(in Guid service, in Guid iid);
    }

    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellBrowser
    {
        void GetWindow();
        void ContextSensitiveHelp();
        void InsertMenusSB();
        void SetMenuSB();
        void RemoveMenusSB();
        void SetStatusTextSB();
        void EnableModelessSB();
        void TranslateAcceleratorSB();
        [PreserveSig] int BrowseObject(nint absolutePidl, uint flags);
        void GetViewStateStream();
        void GetControlWindow();
        void SendControlMsg();
        IShellView ActiveView();
    }

    [ComImport, Guid("000214E3-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellView
    {
        nint GetWindow();
        void ContextSensitiveHelp();
        void TranslateAccelerator();
        void EnableModeless();
        void UIActivate();
        [PreserveSig] int Refresh();
        void CreateViewWindow();
        void DestroyViewWindow();
        void GetCurrentInfo();
        void AddPropertySheetPages();
        void SaveViewState();
        [PreserveSig] int SelectItem(nint child, uint flags);
    }

    [ComImport, Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFolderView
    {
        void GetCurrentViewMode();
        void SetCurrentViewMode();
        IPersistFolder2 GetFolder(in Guid iid);
        void Item();
        int ItemCount(uint flags);
        IShellItemArray Items(uint flags, in Guid iid);
    }

    [ComImport, Guid("1AC3D9F0-175C-11D1-95BE-00609797EA4F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPersistFolder2
    {
        void GetClassID();
        void Initialize();
        nint GetCurFolder();
    }

    [ComImport, Guid("B63EA76D-1F85-456F-A19C-48159EFA858B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemArray
    {
        void BindToHandler();
        void GetPropertyStore();
        void GetPropertyDescriptionList();
        void GetAttributes();
        int GetCount();
        IShellItem ItemAt(int index);
    }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler();
        void GetParent();
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetDisplayName(uint kind);
    }
}
