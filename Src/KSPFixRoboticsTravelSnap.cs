using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace com.github.lhervier.ksp.fix.roboticstravelsnap
{
    /// <summary>
    /// Installs the fix the settings turn on, once, when KSP starts: from then on, a piston, hinge or rotation servo
    /// saved while moving resumes its travel where it was when the game is loaded again.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class KSPFixRoboticsTravelSnap : MonoBehaviour
    {
        private const string HarmonyId = "com.github.lhervier.ksp.fix.roboticstravelsnap";

        private void Start()
        {
            Settings.Load();
            string version = typeof(KSPFixRoboticsTravelSnap).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            Log.Info($"Version {version}, keepDriveTarget {Settings.KeepDriveTarget}, log level {Log.Level}");
            if (!Settings.KeepDriveTarget)
            {
                return;
            }
            try
            {
                KeepDriveTarget.Install(new Harmony(HarmonyId));
                Log.Info("Keep drive target fix installed");
            }
            catch (Exception e)
            {
                Log.Error("Could not install the keep drive target fix, a servo saved while moving can still snap to " +
                    $"its target when the game is loaded, as without it: {e}");
            }
        }
    }
}
