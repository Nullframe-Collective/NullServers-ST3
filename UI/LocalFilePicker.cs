using System.Runtime.InteropServices;

namespace NullServers.UI;

internal static class LocalFilePicker
{
    private const int Explorer = 0x00080000;
    private const int FileMustExist = 0x00001000;
    private const int PathMustExist = 0x00000800;
    private const int NoChangeDirectory = 0x00000008;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OpenFileName
    {
        internal int Size;
        internal IntPtr Owner;
        internal IntPtr Instance;
        internal IntPtr Filter;
        internal IntPtr CustomFilter;
        internal int MaxCustomFilter;
        internal int FilterIndex;
        internal IntPtr File;
        internal int MaxFile;
        internal IntPtr FileTitle;
        internal int MaxFileTitle;
        internal string InitialDirectory;
        internal string Title;
        internal int Flags;
        internal ushort FileOffset;
        internal ushort FileExtension;
        internal IntPtr DefaultExtension;
        internal IntPtr CustomData;
        internal IntPtr Hook;
        internal IntPtr TemplateName;
        internal IntPtr Reserved;
        internal int ReservedValue;
        internal int ExtendedFlags;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr GetActiveWindow();

    [DllImport("comdlg32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetOpenFileNameW(ref OpenFileName options);

    [DllImport("comdlg32.dll", ExactSpelling = true)]
    private static extern int CommDlgExtendedError();

    internal static string Choose(string title, string label, string extensions)
    {
        const int capacity = 32768;
        IntPtr file = Marshal.AllocHGlobal(capacity * sizeof(char));
        IntPtr filter = IntPtr.Zero;
        try
        {
            filter = Marshal.StringToHGlobalUni($"{label} ({extensions})\0{extensions}\0All files\0*.*\0\0");
            Marshal.WriteInt16(file, 0);
            OpenFileName options = new()
            {
                Size = Marshal.SizeOf<OpenFileName>(),
                Owner = GetActiveWindow(),
                File = file,
                MaxFile = capacity,
                Filter = filter,
                FilterIndex = 1,
                Title = title,
                Flags = Explorer | FileMustExist | PathMustExist | NoChangeDirectory
            };

            if (GetOpenFileNameW(ref options))
            {
                return Marshal.PtrToStringUni(file);
            }

            int error = CommDlgExtendedError();
            if (error != 0)
            {
                throw new IOException("The file picker could not open (" + error + ").");
            }

            return null;
        }
        finally
        {
            Marshal.FreeHGlobal(filter);
            Marshal.FreeHGlobal(file);
        }
    }
}
