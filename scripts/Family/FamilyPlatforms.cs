using System;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Good.Family.Client;
using Good.Family.Core;
using GoodGulp.Players;

namespace GoodGulp.Family;

/// <summary>What Good Family integration means on the current system.</summary>
public static class FamilyPlatforms
{
    /// <summary>False where Good Family does not exist, so nobody is told to install it.</summary>
    public static bool HasFamilyApp => OperatingSystem.IsWindows() || OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

    public static IFamilyStoreLocator CreateLocator(string? testDirectory) =>
        testDirectory is not null ? new DesktopFamilyLocator(testDirectory)
        : OperatingSystem.IsAndroid() ? new AndroidFamilyLocator()
        : OperatingSystem.IsIOS() ? new UnsupportedLocator()
        : new DesktopFamilyLocator();

    /// <summary>False when Good Family is not installed or cannot be opened.</summary>
    public static bool OpenFamilyApp(IFamilyStoreLocator locator)
    {
        if (locator is AndroidFamilyLocator android)
            return android.Open();
        if (OperatingSystem.IsWindows())
        {
            // Without this check Windows offers to search its store for an app.
            using var scheme = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(FamilyPlatform.UrlScheme);
            if (scheme is null)
                return false;
        }
        return HasFamilyApp && OS.ShellOpen($"{FamilyPlatform.UrlScheme}://open") == Error.Ok;
    }

    /// <summary>
    /// iOS needs the App Group store, which Good Family offers only to .NET for iOS apps. Playing standalone there
    /// would bypass the family's rules, so this refuses until a supported route exists.
    /// </summary>
    private sealed class UnsupportedLocator : IFamilyStoreLocator
    {
        public event EventHandler? Changed { add { } remove { } }

        public Task<IFamilyClientStore?> LocateAsync(CancellationToken cancellationToken) =>
            throw new FamilyStoreException(FamilyStoreError.Misconfigured, "Good Gulp can't use Good Family on this system yet.");
    }
}
