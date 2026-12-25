using System;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Good.Family.Client;
using Good.Family.Core;
using Good.Family.Storage;

namespace GoodGulp.Family;

/// <summary>
/// Reaches the Good Family app through its content provider, using the client's real protocol. Follows the official
/// Android locator, which is internal and needs .NET for Android: only "not installed" means standalone, and a
/// provider that is disabled, signed differently or failing is always an error.
/// </summary>
public sealed class AndroidFamilyLocator : IFamilyStoreLocator
{
    private const int Attempts = 3;
    private const int SignatureMatch = 0;

    // Godot inspects every Java class on first use, which takes seconds. Only touch this in the background.
    private readonly Lazy<GodotObject> _context = new(() => Engine.GetSingleton("AndroidRuntime").Call("getApplicationContext").AsGodotObject());
    private FamilyProtocolClient? _client;

    // A ContentObserver would need a Java subclass. The client's regular checkpoints notice changes instead.
    public event EventHandler? Changed { add { } remove { } }

    public Task<IFamilyClientStore?> LocateAsync(CancellationToken cancellationToken) => Task.Run<IFamilyClientStore?>(() =>
    {
        lock (JavaLock)
        {
            var packages = Object(_context.Value, "getPackageManager");
            // The package, not the provider: a disabled provider must not look like an uninstalled app.
            packages.Call("getPackageInfo", FamilyPlatform.AndroidPackage, 0);
            if (TakeException() is { } problem)
            {
                if (!problem.Contains("NameNotFoundException"))
                    throw new FamilyStoreException(FamilyStoreError.Transient, "Good Family could not be checked.");
                return _client = null;
            }

            if (_client is null)
            {
                var match = packages.Call("checkSignatures", _context.Value.Call("getPackageName"), FamilyPlatform.AndroidPackage);
                if (TakeException() is not null || match.VariantType != Variant.Type.Int || match.AsInt32() != SignatureMatch)
                    throw new FamilyStoreException(FamilyStoreError.AccessDenied, "The installed Good Family app is signed differently from this game.");
                _client = new FamilyProtocolClient(CallAsync);
            }
            return _client;
        }
    }, cancellationToken);

    /// <summary>False when Good Family is not installed or cannot be opened.</summary>
    public bool Open()
    {
        const int newTask = 0x10000000;
        lock (JavaLock)
        {
            var intent = Object(_context.Value, "getPackageManager").Call("getLaunchIntentForPackage", FamilyPlatform.AndroidPackage).AsGodotObject();
            if (TakeException() is not null || intent is null)
                return false;
            intent.Call("addFlags", newTask);
            _context.Value.Call("startActivity", intent);
            return TakeException() is null;
        }
    }

    private Task<string?> CallAsync(string method, string json, CancellationToken cancellationToken) => Task.Run(async () =>
    {
        for (var attempt = 1; ; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string? problem;
            lock (JavaLock)
            {
                if (TryCall(method, json, out var answer, out problem))
                    return answer;
            }
            if (problem?.Contains("SecurityException") == true)
                throw new FamilyStoreException(FamilyStoreError.AccessDenied, "Good Family refused this game.");
            // Usually the provider process died; it is started again by the next call.
            if (attempt == Attempts)
                throw new FamilyStoreException(FamilyStoreError.Transient, "Good Family is not responding.");
            await Task.Delay(150 * attempt, cancellationToken).ConfigureAwait(false);
        }
    }, cancellationToken);

    private bool TryCall(string method, string json, out string? answer, out string? problem)
    {
        answer = null;
        var uri = JavaClassWrapper.Wrap("android.net.Uri").Call("parse", "content://" + FamilyPlatform.AndroidAuthority);
        // An unstable client: if the provider process dies, this game gets an exception instead of being killed too.
        var provider = Object(_context.Value, "getContentResolver").Call("acquireUnstableContentProviderClient", uri).AsGodotObject();
        problem = TakeException();
        if (problem is not null || provider is null)
            return false;
        try
        {
            var extras = JavaClassWrapper.Wrap("android.os.Bundle").Call("Bundle").AsGodotObject();
            extras.Call("putString", FamilyPlatform.AndroidPayloadKey, json);
            // The provider ignores the second argument; Godot cannot pass null for a Java String.
            var result = provider.Call("call", method, "", extras).AsGodotObject();
            problem = TakeException();
            if (problem is not null || result is null)
                return false;
            var text = result.Call("getString", FamilyPlatform.AndroidPayloadKey);
            answer = text.VariantType == Variant.Type.Nil ? null : text.AsString();
            return true;
        }
        finally
        {
            provider.Call("close");
            TakeException();
        }
    }

    // Godot keeps one pending Java exception for the whole process.
    private static readonly object JavaLock = new();

    private static GodotObject Object(GodotObject owner, string getter) =>
        owner.Call(getter).AsGodotObject() ?? throw new FamilyStoreException(FamilyStoreError.Transient, "Android did not answer.");

    // Only the type is kept, because messages could contain family data.
    private static string? TakeException() =>
        JavaClassWrapper.GetException()?.Call("toString").AsString().Split(':')[0];
}
