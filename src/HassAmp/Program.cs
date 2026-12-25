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
        var store = new ProfileStore(Environment.GetEnvironmentVariable("HASSAMP_PROFILE") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HassAmp"));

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
                try { skin = ClassicSkin.Load(SkinArchive.ReadFile(store.SkinPath)); }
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
