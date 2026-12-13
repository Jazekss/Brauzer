using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Brauzer;

/// <summary>
/// Paroļu atklāšanai / labošanai: Windows Hello (seja, pirksts, PIN), ja nav – Windows paroles logs.
/// Apstiprinājums der 5 minūtes (kā Chrome / Edge).
/// </summary>
public static class Verify
{
    static DateTime okUntil;

    public static async Task<bool> UserAsync(Window owner, string reason)
    {
        if (DateTime.Now < okUntil) return true;
        bool ok;
        try
        {
            var avail = await Windows.Security.Credentials.UI.UserConsentVerifier.CheckAvailabilityAsync();
            if (avail == Windows.Security.Credentials.UI.UserConsentVerifierAvailability.Available)
            {
                var hwnd = new WindowInteropHelper(owner).Handle;
                var res = await Windows.Security.Credentials.UI.UserConsentVerifierInterop.RequestVerificationForWindowAsync(hwnd, reason);
                ok = res == Windows.Security.Credentials.UI.UserConsentVerificationResult.Verified;
            }
            else ok = WindowsPassword(owner, reason);
        }
        catch (Exception ex) { App.Log(ex); ok = WindowsPassword(owner, reason); }
        if (ok) okUntil = DateTime.Now.AddMinutes(5);
        return ok;
    }

    // ---------- Windows paroles logs (CredUI) + pārbaude ar LogonUser ----------

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct CREDUI_INFO { public int cbSize; public IntPtr hwndParent; public string pszMessageText; public string pszCaptionText; public IntPtr hbmBanner; }

    [DllImport("credui.dll", CharSet = CharSet.Unicode)]
    static extern int CredUIPromptForWindowsCredentials(ref CREDUI_INFO info, int authError, ref uint authPackage, IntPtr inBuf, uint inSize,
        out IntPtr outBuf, out uint outSize, ref bool save, int flags);
    [DllImport("credui.dll", CharSet = CharSet.Unicode)]
    static extern bool CredUnPackAuthenticationBuffer(int flags, IntPtr buf, uint size, System.Text.StringBuilder user, ref int userLen,
        System.Text.StringBuilder domain, ref int domainLen, System.Text.StringBuilder pass, ref int passLen);
    [DllImport("ole32.dll")] static extern void CoTaskMemFree(IntPtr p);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool LogonUser(string user, string? domain, string pass, int type, int provider, out IntPtr token);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    static bool WindowsPassword(Window owner, string reason)
    {
        var info = new CREDUI_INFO { hwndParent = new WindowInteropHelper(owner).Handle, pszCaptionText = "Brauzer", pszMessageText = reason };
        info.cbSize = Marshal.SizeOf(info);
        uint pkg = 0; bool save = false;
        const int CREDUIWIN_ENUMERATE_CURRENT_USER = 0x200;
        if (CredUIPromptForWindowsCredentials(ref info, 0, ref pkg, IntPtr.Zero, 0, out var buf, out var size, ref save, CREDUIWIN_ENUMERATE_CURRENT_USER) != 0) return false;
        try
        {
            int ul = 256, dl = 256, pl = 256;
            var u = new System.Text.StringBuilder(ul); var d = new System.Text.StringBuilder(dl); var p = new System.Text.StringBuilder(pl);
            if (!CredUnPackAuthenticationBuffer(0, buf, size, u, ref ul, d, ref dl, p, ref pl)) return false;
            var user = u.ToString(); string? dom = d.Length > 0 ? d.ToString() : null;
            var i = user.IndexOf('\\'); if (i > 0) { dom = user[..i]; user = user[(i + 1)..]; }
            // LOGON32_LOGON_INTERACTIVE; Microsoft konts strādā arī ar e-pastu kā lietotāju
            var ok = LogonUser(user, dom, p.ToString(), 2, 0, out var tok);
            if (ok) CloseHandle(tok);
            p.Clear();
            return ok;
        }
        finally { CoTaskMemFree(buf); }
    }
}
