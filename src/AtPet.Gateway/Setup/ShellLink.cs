using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;

namespace AtPet.Gateway.Setup;

/// <summary>Reads where a Windows shortcut points without resolving or starting it.</summary>
[SupportedOSPlatform("windows")]
internal static partial class ShellLink
{
    const uint InProcessServer = 1, RawPath = 4;
    const int MaxPath = 32768;
    static readonly StrategyBasedComWrappers Wrappers = new();

    /// <summary>Call from a single-threaded apartment, where the shell's own implementation lives.</summary>
    /// <returns>Null for shortcuts to something other than a file.</returns>
    /// <exception cref="COMException">The file is not a readable shortcut.</exception>
    public static unsafe string? ReadTarget(string path)
    {
        var classId = new Guid("00021401-0000-0000-C000-000000000046");
        var interfaceId = typeof(IShellLink).GUID;
        Marshal.ThrowExceptionForHR(CoCreateInstance(in classId, 0, InProcessServer, in interfaceId, out nint instance));
        object link;
        try { link = Wrappers.GetOrCreateObjectForComInstance(instance, CreateObjectFlags.UniqueInstance); }
        finally { Marshal.Release(instance); }
        try
        {
            ((IPersistFile)link).Load(path, 0);
            char[] target = new char[MaxPath];
            fixed (char* buffer = target)
            {
                return ((IShellLink)link).GetPath(buffer, target.Length, 0, RawPath) == 0
                    ? Environment.ExpandEnvironmentVariables(new string(buffer)) : null;
            }
        }
        finally { ((ComObject)link).FinalRelease(); }
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid classId, nint outer, uint context, in Guid interfaceId, out nint instance);

    // Only the first method is declared. The others follow it in the vtable, so they can be left out.
    [GeneratedComInterface, Guid("000214F9-0000-0000-C000-000000000046")]
    internal unsafe partial interface IShellLink
    {
        [PreserveSig]
        int GetPath(char* path, int length, nint findData, uint flags);
    }

    [GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16), Guid("0000010B-0000-0000-C000-000000000046")]
    internal partial interface IPersistFile
    {
        void GetClassID(out Guid classId);
        [PreserveSig]
        int IsDirty();
        void Load(string path, uint mode);
    }
}
