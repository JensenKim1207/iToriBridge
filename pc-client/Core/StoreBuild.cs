// Detects whether this process runs from an MSIX package (Microsoft Store install).
using System.Runtime.InteropServices;
using System.Text;

namespace IToriBridge.Core;

/// <summary>Detects whether this process runs from an MSIX package (Microsoft Store install).</summary>
public static class StoreBuild
{
    private const int APPMODEL_ERROR_NO_PACKAGE = 15700;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetCurrentPackageFullName(ref int packageFullNameLength, StringBuilder? packageFullName);

    private static readonly Lazy<bool> _packaged = new(() =>
    {
        try
        {
            int len = 0;
            return GetCurrentPackageFullName(ref len, null) != APPMODEL_ERROR_NO_PACKAGE;
        }
        catch { return false; }
    });

#if ITB_TESTS
    /// <summary>Test-only override (compiled only into the console test runner with ITB_TESTS).</summary>
    public static bool? TestOverrideIsStore;
#endif

    /// <summary>True when installed from the Microsoft Store (MSIX). Also true if compiled with STORE_BUILD.</summary>
    public static bool IsStore
    {
        get
        {
#if ITB_TESTS
            if (TestOverrideIsStore is bool forced) return forced;
#endif
#if STORE_BUILD
            return true;
#else
            return _packaged.Value;
#endif
        }
    }
}
