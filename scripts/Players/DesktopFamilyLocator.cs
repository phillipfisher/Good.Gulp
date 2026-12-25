using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Good.Family.Client;
using Good.Family.Core;
using Good.Family.Storage;

namespace GoodGulp.Players;

/// <summary>
/// Opens the shared family through Good Family's own storage package. This mirrors WindowsFamilyStore, which exists
/// only in the client's Windows build and needs WinRT and WinUI. Good Family has no macOS or Linux version, so
/// there Good Gulp is always standalone.
/// </summary>
/// <param name="testDirectory">Development only: a throwaway family instead of the real one.</param>
public sealed partial class DesktopFamilyLocator(string? testDirectory = null) : IFamilyStoreLocator
{
    private const int AppModelErrorNoPackage = 15700;
    private SqliteFamilyStore? _store;

    // Like the official Windows client, relies on the client's regular checkpoints to notice changes.
    public event EventHandler? Changed { add { } remove { } }

    public Task<IFamilyClientStore?> LocateAsync(CancellationToken cancellationToken)
    {
        if (_store is null && (testDirectory is not null || OperatingSystem.IsWindows()))
            _store = new SqliteFamilyStore(Path.Combine(testDirectory ?? SharedDirectory(), SqliteFamilyStore.FileName));
        return Task.FromResult<IFamilyClientStore?>(_store);
    }

    private static string SharedDirectory()
    {
        // MSIX gives each app a private copy of this folder, which would silently split the family.
        var length = 0;
        if (GetCurrentPackageFullName(ref length, 0) != AppModelErrorNoPackage)
            throw new FamilyStoreException(FamilyStoreError.Misconfigured, "MSIX-packaged builds cannot share Good Family data yet.");
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GoodGames", "GoodFamily");
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetCurrentPackageFullName(ref int length, nint name);
}
