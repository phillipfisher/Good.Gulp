using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Good.Family.Client;
using Good.Family.Core;
using Good.Family.Storage;

namespace GoodGulp.Family;

/// <summary>
/// Opens the shared family in the App Group through Good Family's own storage package. This mirrors AppleFamilyStore,
/// which exists only in the client's .NET for iOS build. The few system calls go through the Objective-C runtime.
/// Good Family does not have to be installed: whichever Good Game starts first creates the store.
/// </summary>
public sealed class AppleFamilyLocator : IFamilyStoreLocator
{
    private SqliteFamilyStore? _store;

    // Like the official iOS client, relies on the client's regular checkpoints to notice changes.
    public event EventHandler? Changed { add { } remove { } }

    public Task<IFamilyClientStore?> LocateAsync(CancellationToken cancellationToken) => Task.FromResult<IFamilyClientStore?>(_store ??= Open());

    private static SqliteFamilyStore Open()
    {
        var pool = objc_autoreleasePoolPush();
        try
        {
            var manager = Send(objc_getClass("NSFileManager"), "defaultManager");
            var container = Send(manager, "containerURLForSecurityApplicationGroupIdentifier:", Text(FamilyPlatform.AppGroup));
            // Nil means the entitlement or provisioning is wrong. A private store here would silently split the family.
            if (container == 0)
                throw new FamilyStoreException(FamilyStoreError.Misconfigured, "This build is missing the Good Games App Group entitlement.");
            var path = Marshal.PtrToStringUTF8(Send(Send(container, "path"), "UTF8String"))!;
            var directory = Path.Combine(path, "GoodFamily");
            Directory.CreateDirectory(directory);

            // Readable PINs and photos stay on the device, as in the official client.
            var url = Send(objc_getClass("NSURL"), "fileURLWithPath:", Text(directory));
            var yes = SendBool(objc_getClass("NSNumber"), sel_registerName("numberWithBool:"), 1);
            Send(url, "setResourceValue:forKey:error:", yes, Text("NSURLIsExcludedFromBackupKey"));
            return new SqliteFamilyStore(Path.Combine(directory, SqliteFamilyStore.FileName), operationScope: () => new BackgroundScope());
        }
        finally
        {
            objc_autoreleasePoolPop(pool);
        }
    }

    /// <summary>Keeps the app from being suspended while it holds the file lock, for which iOS would end it.</summary>
    private sealed class BackgroundScope : IDisposable
    {
        private readonly nint _application = Send(objc_getClass("UIApplication"), "sharedApplication");
        private readonly nint _id;

        public BackgroundScope()
        {
            var pool = objc_autoreleasePoolPush();
            _id = Send(_application, "beginBackgroundTaskWithName:expirationHandler:", Text("GoodFamilyStore"));
            objc_autoreleasePoolPop(pool);
        }

        public void Dispose() => Send(_application, "endBackgroundTask:", _id);
    }

    private const string ObjectiveC = "/usr/lib/libobjc.A.dylib";

    private static nint Text(string value) => SendText(objc_getClass("NSString"), sel_registerName("stringWithUTF8String:"), value);

    // Unused arguments are zero, which every method above reads as nil or ignores.
    private static nint Send(nint target, string method, nint a = 0, nint b = 0, nint c = 0) => objc_msgSend(target, sel_registerName(method), a, b, c);

    [DllImport(ObjectiveC)]
    private static extern nint objc_getClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(ObjectiveC)]
    private static extern nint sel_registerName([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(ObjectiveC)]
    private static extern nint objc_msgSend(nint target, nint selector, nint a, nint b, nint c);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern nint SendText(nint target, nint selector, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern nint SendBool(nint target, nint selector, byte value);

    [DllImport(ObjectiveC)]
    private static extern nint objc_autoreleasePoolPush();

    [DllImport(ObjectiveC)]
    private static extern void objc_autoreleasePoolPop(nint pool);
}
