using System.Security.Cryptography;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;

namespace StaySphere.Web.Services;

/// <summary>Dark-mode preference in ProtectedLocalStorage (survives a tab close, unlike AuthSession's session storage) — falls back to the OS preference when nothing has been chosen yet.</summary>
public class ThemeService(ProtectedLocalStorage storage)
{
    private const string StorageKey = "staysphere-dark-mode";

    public bool IsDarkMode { get; private set; }

    public event Action? Changed;

    public async Task InitializeAsync(bool systemPrefersDark)
    {
        try
        {
            var stored = await storage.GetAsync<bool>(StorageKey);
            IsDarkMode = stored.Success ? stored.Value : systemPrefersDark;
        }
        catch (CryptographicException)
        {
            IsDarkMode = systemPrefersDark;
        }
    }

    public async Task SetAsync(bool isDarkMode)
    {
        IsDarkMode = isDarkMode;
        await storage.SetAsync(StorageKey, isDarkMode);
        Changed?.Invoke();
    }
}
