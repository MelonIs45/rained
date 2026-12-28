using System.Runtime.InteropServices;
using System.Runtime.Versioning;
namespace Rained;

/// <summary>
/// The file dialog of the operating system. Only implemented for Windows.
/// </summary>
static class NativeFileDialog
{
    public enum DialogMode
    {
        Open,
        OpenMultiple,
        Save,
        Folder,
        MultipleFolders
    }

    public static bool IsSupported => OperatingSystem.IsWindows();

    /// <summary>
    /// Show the dialog without blocking the calling thread.
    /// </summary>
    /// <param name="owner">Handle of the window that will be blocked while the dialog is open.</param>
    /// <param name="mode">What to select.</param>
    /// <param name="directory">The initial directory.</param>
    /// <param name="fileName">The initial file name.</param>
    /// <param name="filters">Names and patterns of the file filters, i.e. ("Text", "*.txt;*.md").</param>
    /// <param name="filterIndex">Index of the initial filter.</param>
    /// <returns>The selected paths, or an empty array if the user canceled.</returns>
    public static Task<string[]> ShowAsync(
        nint owner, DialogMode mode, string directory, string fileName,
        (string name, string pattern)[] filters, int filterIndex
    )
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();

        var completion = new TaskCompletionSource<string[]>(TaskCreationOptions.RunContinuationsAsynchronously);

        // the dialog requires a single-threaded apartment
        var thread = new Thread(() =>
        {
            if (!OperatingSystem.IsWindows()) return;

            try
            {
                completion.SetResult(Show(owner, mode, directory, fileName, filters, filterIndex));
            }
            catch (Exception e)
            {
                completion.SetException(e);
            }
        })
        {
            IsBackground = true,
            Name = "File Dialog"
        };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        return completion.Task;
    }

    [SupportedOSPlatform("windows")]
    private static string[] Show(
        nint owner, DialogMode mode, string directory, string fileName,
        (string name, string pattern)[] filters, int filterIndex
    )
    {
        var isSave = mode == DialogMode.Save;
        var isFolder = mode is DialogMode.Folder or DialogMode.MultipleFolders;
        var type = Type.GetTypeFromCLSID(isSave ? ClsidFileSaveDialog : ClsidFileOpenDialog, true)!;
        var dialog = (IFileDialog)Activator.CreateInstance(type)!;

        try
        {
            dialog.GetOptions(out var options);
            options |= FileDialogOptions.ForceFileSystem | FileDialogOptions.NoChangeDir;
            if (isFolder) options |= FileDialogOptions.PickFolders;
            if (mode is DialogMode.OpenMultiple or DialogMode.MultipleFolders) options |= FileDialogOptions.AllowMultiSelect;
            options |= isSave ? FileDialogOptions.OverwritePrompt : FileDialogOptions.PathMustExist;
            if (!isSave && !isFolder) options |= FileDialogOptions.FileMustExist;
            dialog.SetOptions(options);

            if (!isFolder && filters.Length > 0)
            {
                var specs = new FilterSpec[filters.Length];
                for (int i = 0; i < specs.Length; i++)
                    specs[i] = new FilterSpec { Name = filters[i].name, Pattern = filters[i].pattern };

                dialog.SetFileTypes((uint)specs.Length, specs);
                dialog.SetFileTypeIndex((uint)filterIndex + 1); // one-based

                // the dialog will change the extension along with the filter
                var ext = Path.GetExtension(filters[filterIndex].pattern.Split(';')[0]);
                if (isSave && ext is not (".*" or ""))
                    dialog.SetDefaultExtension(ext[1..]);
            }

            if (fileName.Length > 0)
                dialog.SetFileName(fileName);

            var shellItemId = typeof(IShellItem).GUID;
            if (SHCreateItemFromParsingName(directory, 0, ref shellItemId, out var folder) == 0)
                dialog.SetFolder(folder);

            var result = dialog.Show(owner);
            if (result == HResultCancelled) return [];
            Marshal.ThrowExceptionForHR(result);

            if (isSave)
            {
                dialog.GetResult(out var item);
                return [GetPath(item)];
            }

            ((IFileOpenDialog)dialog).GetResults(out var items);
            items.GetCount(out var count);

            var paths = new string[count];
            for (uint i = 0; i < count; i++)
            {
                items.GetItemAt(i, out var item);
                paths[i] = GetPath(item);
            }

            return paths;
        }
        finally
        {
            Marshal.FinalReleaseComObject(dialog);
        }
    }

    private static string GetPath(IShellItem item)
    {
        const uint SIGDN_FILESYSPATH = 0x80058000;
        item.GetDisplayName(SIGDN_FILESYSPATH, out var path);
        return path;
    }

    #region COM definitions

    private const int HResultCancelled = unchecked((int)0x800704C7);
    private static readonly Guid ClsidFileOpenDialog = new("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7");
    private static readonly Guid ClsidFileSaveDialog = new("C0B4E2F3-BA21-4773-8DBA-335EC946EB8B");

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string path, nint bindContext, ref Guid iid, out IShellItem item);

    [Flags]
    private enum FileDialogOptions : uint
    {
        OverwritePrompt = 0x2,
        NoChangeDir = 0x8,
        PickFolders = 0x20,
        ForceFileSystem = 0x40,
        AllowMultiSelect = 0x200,
        PathMustExist = 0x800,
        FileMustExist = 0x1000,
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FilterSpec
    {
        [MarshalAs(UnmanagedType.LPWStr)] public string Name;
        [MarshalAs(UnmanagedType.LPWStr)] public string Pattern;
    }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(nint bindContext, ref Guid handler, ref Guid iid, out nint result);
        void GetParent(out IShellItem parent);
        void GetDisplayName(uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        void GetAttributes(uint mask, out uint attributes);
        void Compare(IShellItem other, uint hint, out int order);
    }

    [ComImport, Guid("B63EA76D-1F85-456F-A19C-48159EFA858B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemArray
    {
        void BindToHandler(nint bindContext, ref Guid handler, ref Guid iid, out nint result);
        void GetPropertyStore(int flags, ref Guid iid, out nint result);
        void GetPropertyDescriptionList(nint keyType, ref Guid iid, out nint result);
        void GetAttributes(int flags, uint mask, out uint attributes);
        void GetCount(out uint count);
        void GetItemAt(uint index, out IShellItem item);
        void EnumItems(out nint enumItems);
    }

    // the order of the methods must match the interface definition in shobjidl_core.h
    [ComImport, Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileDialog
    {
        [PreserveSig] int Show(nint owner);
        void SetFileTypes(uint count, [MarshalAs(UnmanagedType.LPArray)] FilterSpec[] filters);
        void SetFileTypeIndex(uint index);
        void GetFileTypeIndex(out uint index);
        void Advise(nint events, out uint cookie);
        void Unadvise(uint cookie);
        void SetOptions(FileDialogOptions options);
        void GetOptions(out FileDialogOptions options);
        void SetDefaultFolder(IShellItem folder);
        void SetFolder(IShellItem folder);
        void GetFolder(out IShellItem folder);
        void GetCurrentSelection(out IShellItem item);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
        void GetResult(out IShellItem item);
        void AddPlace(IShellItem item, int position);
        void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string extension);
        void Close(int result);
        void SetClientGuid(ref Guid guid);
        void ClearClientData();
        void SetFilter(nint filter);
    }

    [ComImport, Guid("D57C7288-D4AD-4768-BE02-9D969532D960"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOpenDialog : IFileDialog
    {
        // methods of base interfaces need to be redeclared for COM interop
        [PreserveSig] new int Show(nint owner);
        new void SetFileTypes(uint count, [MarshalAs(UnmanagedType.LPArray)] FilterSpec[] filters);
        new void SetFileTypeIndex(uint index);
        new void GetFileTypeIndex(out uint index);
        new void Advise(nint events, out uint cookie);
        new void Unadvise(uint cookie);
        new void SetOptions(FileDialogOptions options);
        new void GetOptions(out FileDialogOptions options);
        new void SetDefaultFolder(IShellItem folder);
        new void SetFolder(IShellItem folder);
        new void GetFolder(out IShellItem folder);
        new void GetCurrentSelection(out IShellItem item);
        new void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
        new void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        new void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
        new void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
        new void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
        new void GetResult(out IShellItem item);
        new void AddPlace(IShellItem item, int position);
        new void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string extension);
        new void Close(int result);
        new void SetClientGuid(ref Guid guid);
        new void ClearClientData();
        new void SetFilter(nint filter);
        void GetResults(out IShellItemArray items);
        void GetSelectedItems(out IShellItemArray items);
    }

    #endregion
}
