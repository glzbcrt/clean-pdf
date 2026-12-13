using System.Runtime.InteropServices;
using CleanPdf.ShellExtension;

namespace CleanPdf.ShellExtension.Tests;

public sealed class NativeComHostTests
{
    [Fact]
    public void NativeClassFactoryExposesTheExplorerCommandAbi()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { VerifyNativeHost(); }
            catch (Exception exception) { failure = exception; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Native COM activation timed out.");
        if (failure is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static void VerifyNativeHost()
    {
        var root = ExplorerCommandTests.FindRoot();
        var configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
        var path = Path.Combine(root, "src", "CleanPdf.ShellExtension", "bin", configuration,
            "net10.0-windows", "CleanPdf.ShellExtension.comhost.dll");
        var library = NativeLibrary.Load(path);
        nint factory = 0;
        nint command = 0;
        nint title = 0;
        try
        {
            var getFactory = Marshal.GetDelegateForFunctionPointer<GetClassObject>(NativeLibrary.GetExport(library, "DllGetClassObject"));
            var clsid = new Guid(CleanPdfExplorerCommand.ClassId);
            var factoryIid = new Guid("00000001-0000-0000-C000-000000000046");
            Assert.Equal(0, getFactory(in clsid, in factoryIid, out factory));
            var create = Method<CreateInstance>(factory, 3);
            var commandIid = typeof(IExplorerCommand).GUID;
            Assert.Equal(0, create(factory, 0, in commandIid, out command));
            Assert.Equal(0, Method<GetString>(command, 3)(command, 0, out title));
            Assert.Equal("Clean PDF annotations", Marshal.PtrToStringUni(title));
            Assert.Equal(0, Method<GetGuid>(command, 6)(command, out var actualId));
            Assert.Equal(clsid, actualId);
            Assert.Equal(0, Method<GetState>(command, 7)(command, 0, false, out var state));
            Assert.Equal(2u, state);
            VerifyShellSelection(command, root);
            Assert.Equal(0, Method<GetFlags>(command, 9)(command, out var flags));
            Assert.Equal(0u, flags);
        }
        finally
        {
            if (title != 0) Marshal.FreeCoTaskMem(title);
            if (command != 0) Marshal.Release(command);
            if (factory != 0) Marshal.Release(factory);
            // Keep the COM host loaded: hostfxr retains callbacks into this module.
            GC.KeepAlive(library);
        }
    }

    private static void VerifyShellSelection(nint command, string root)
    {
        Directory.CreateDirectory(Path.Combine(root, "tmp"));
        var paths = Enumerable.Range(0, 2).Select(index => Path.Combine(root, "tmp", $"native-selection-{Guid.NewGuid():N}-{index}.pdf")).ToArray();
        foreach (var path in paths)
            File.WriteAllText(path, "The menu inspects filesystem paths without parsing PDF content.");
        var pidls = new nint[paths.Length];
        nint selection = 0;
        try
        {
            for (var index = 0; index < paths.Length; index++)
                Assert.Equal(0, SHParseDisplayName(paths[index], 0, out pidls[index], 0, out _));
            Assert.Equal(0, SHCreateShellItemArrayFromIDLists((uint)pidls.Length, pidls, out selection));
            Assert.Equal(0, Method<GetState>(command, 7)(command, selection, false, out var state));
            Assert.Equal(0u, state);
        }
        finally
        {
            if (selection != 0) Marshal.Release(selection);
            foreach (var pidl in pidls)
                if (pidl != 0) Marshal.FreeCoTaskMem(pidl);
            foreach (var path in paths)
                File.Delete(path);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHParseDisplayName(string path, nint bindContext, out nint pidl, uint attributeMask, out uint attributes);
    [DllImport("shell32.dll", PreserveSig = true)]
    private static extern int SHCreateShellItemArrayFromIDLists(uint count, [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] nint[] pidls, out nint selection);

    private static T Method<T>(nint instance, int slot) where T : Delegate
        => Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), slot * nint.Size));

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetClassObject(in Guid classId, in Guid interfaceId, out nint factory);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CreateInstance(nint factory, nint outer, in Guid interfaceId, out nint instance);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetString(nint command, nint selection, out nint text);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetGuid(nint command, out Guid value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetState(nint command, nint selection, [MarshalAs(UnmanagedType.Bool)] bool okToBeSlow, out uint state);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetFlags(nint command, out uint flags);
}
