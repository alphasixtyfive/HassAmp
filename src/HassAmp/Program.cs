using System.Security.Cryptography;
using System.Text;
using HassAmp.Classic;
using HassAmp.Services;

namespace HassAmp;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args is ["--updated", var parent] && int.TryParse(parent, out int pid) && pid > 0)
            AppUpdate.FinishRestart(pid);
        ApplicationConfiguration.Initialize();
        var directory = Environment.GetEnvironmentVariable("HASSAMP_PROFILE") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HassAmp");

        // Each profile has one player. The updater waits for the old copy before getting here.
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)).ToUpperInvariant();
        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)));
        using var activate = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\HassAmp." + id, out bool first);
        if (!first)
        {
            activate.Set();
            return;
        }

        using var ui = new WindowsFormsSynchronizationContext();
        var listener = ThreadPool.RegisterWaitForSingleObject(activate,
            (_, _) => ui.Post(_ => BringToFront(), null), null, Timeout.Infinite, false);
        try { Run(new ProfileStore(directory)); }
        finally { listener.Unregister(null); }
    }

    private static void BringToFront()
    {
        var forms = Application.OpenForms.Cast<Form>();
        var target = forms.LastOrDefault(f => f.Modal && f.Visible && f.Enabled)
            ?? forms.FirstOrDefault(f => f is PlayerForm);
        if (target == null) return;
        if (target.WindowState == FormWindowState.Minimized) target.WindowState = FormWindowState.Normal;
        target.Activate();
    }

    private static void Run(ProfileStore store)
    {
        Profile? profile;
        try { profile = store.Load(); }
        catch (Exception) { profile = null; }

        while (true)
        {
            var skin = ClassicSkin.Load();
            var firstRun = profile is null;
            if (profile is null)
            {
                using var setup = new PlayerPicker(skin, null);
                if (setup.ShowDialog() != DialogResult.OK || setup.Result is null) return;
                profile = setup.Result;
            }

            var fallback = false;
            if (profile.View == PlayerView.Custom)
            {
                try { skin = ClassicSkin.Load(SkinArchive.ReadFile(store.SkinPath(profile.SkinFile))); }
                catch (Exception)
                {
                    profile = profile with { View = PlayerView.Classic };
                    fallback = true;
                }
            }

            using var player = new PlayerForm(profile, store, skin, firstRun);
            if (fallback) player.ShowStatus("Could not load saved skin");
            Application.Run(player);
            if (!player.SignedOut) return;
            profile = null;
        }
    }
}
