using System;
using Godot;
using Good.Family.Client;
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
        : OperatingSystem.IsIOS() ? new AppleFamilyLocator()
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
}
