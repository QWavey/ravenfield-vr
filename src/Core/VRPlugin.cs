using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace RavenfieldVR.Core
{
    [BepInPlugin(PluginInfo.Guid, PluginInfo.Name, PluginInfo.Version)]
    [BepInProcess("ravenfield.exe")]
    public class VRPlugin : BaseUnityPlugin
    {
        public static VRPlugin Instance { get; private set; }

        /// <summary>Folder containing RavenfieldVR.dll (input manifests live under it).</summary>
        public static string PluginDir { get; private set; }

        private Harmony _harmony;

        private void Awake()
        {
            Instance = this;
            PluginDir = Path.GetDirectoryName(Info.Location);
            Log.Init(Logger);
            VRConfig.Bind(Config);
            Log.Info($"{PluginInfo.Name} {PluginInfo.Version} loading (Unity {Application.unityVersion}).");
            // A test run says so at once (vrshots keeps the player's own last session log, not a test's, even one killed early).
            string[] testArgs = System.Environment.GetCommandLineArgs().Where(a => a.StartsWith("-rfvr-", System.StringComparison.OrdinalIgnoreCase)).ToArray();
            if (testArgs.Length > 0)
            {
                Log.Info("Test run: " + string.Join(" ", testArgs));
            }

            string installProblem = InstallCheck.Run(Paths.GameRootPath);
            bool wantVR = VRConfig.EnableVR.Value;
            string startProblem = null;
            if (installProblem != null)
            {
                // (The runtime just put in place is no fault: logged as one, the first start read as broken in the log; wave 54.)
                if (InstallCheck.IsInstalledNotice(installProblem))
                {
                    Log.Info(installProblem);
                }
                else
                {
                    Log.Error(installProblem);
                }
                startProblem = wantVR ? installProblem : null; // (VR off by the player's own choice: no notice; round-6 scout)
                wantVR = false;
            }

            _harmony = new Harmony(PluginInfo.Guid);
            try
            {
                _harmony.PatchAll(Assembly.GetExecutingAssembly());
                Log.Info($"Applied {_harmony.GetPatchedMethods().Count()} Harmony patches.");
            }
            catch (System.Exception e)
            {
                // A failed patch usually means a game update changed a signature; play flat instead of crashing.
                Log.Exception("Harmony patching failed, VR disabled", e);
                _harmony.UnpatchSelf();
                wantVR = false;
                startProblem = "VR is off: the mod could not hook into this version of the game (" + e.GetType().Name
                               + "; a game update?). Update Ravenfield VR. Playing flat.";
            }

            var host = new GameObject("RavenfieldVR");
            DontDestroyOnLoad(host);
            host.hideFlags = HideFlags.DontSave;
            VRManager manager = host.AddComponent<VRManager>();
            manager.RequestVR = wantVR;
            manager.StartProblem = startProblem;
            // (Each optional part in its own guard: one throwing skipped every one after it, the intro stage and the perf flag; core scout.)
            Log.Guard("SplitGames.Early", Local.SplitGames.Early); // (a game started straight into splitscreen: full screen, "Loading" from now)
            Log.Guard("FlatMultiplayerWindow", () => host.AddComponent<UI.FlatMultiplayerWindow>()); // (F8 without a headset: Tasks 383.8)
            Log.Guard("WorkshopFetch", () => WorkshopFetch.InstallIfAsked(host));
            Log.Guard("AutoTest.Install", AutoTest.Install);
            Log.Guard("IntroStage.Install", () => Rig.IntroStage.Install(manager));
            PerfProbe.Enabled |= System.Environment.GetCommandLineArgs().Any(a => a.Equals("-rfvr-perf", System.StringComparison.OrdinalIgnoreCase));
        }

        private void OnDestroy()
        {
            _harmony?.UnpatchSelf();
        }
    }
}
