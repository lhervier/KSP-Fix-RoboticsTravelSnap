using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using Expansions.Serenity;
using HarmonyLib;
using UnityEngine;

namespace com.github.lhervier.ksp.fix.roboticstravelsnap
{
    /// <summary>
    /// Keeps the intermediate target of a piston, hinge or rotation servo across a save and a load. A servo moves
    /// towards its setpoint through that target (driveTargetPosition for a piston, driveTargetAngle for a hinge or a
    /// rotation servo), which OnFixedUpdate moves at the traverse velocity, and the motor pulls the moving part towards
    /// it. KSP does not save it: at load, ModuleRoboticServoPiston.OnStart puts it on the final setpoint, and the
    /// piston's motor pulls with its full force; the hinge and the rotation servo restart it from their current angle.
    /// And OnFixedUpdate keeps moving it while the vessel is still packed after the load, whether the moving part
    /// follows or not, so that a hinge catches up at several times its speed once the vessel is unpacked.
    /// The fix saves the target with the part, gives it back once the servo has started, and keeps it still while the
    /// part is packed.
    /// </summary>
    internal static class KeepDriveTarget
    {
        /// <summary>The value name in the servo module's node; KSP does not know it and leaves it alone.</summary>
        private const string Key = "driveTarget";

        /// <summary>The intermediate target read from the save, per servo, until the servo starts.</summary>
        private static readonly ConditionalWeakTable<BaseServo, StrongBox<float>> Loaded =
            new ConditionalWeakTable<BaseServo, StrongBox<float>>();

        /// <summary>Patches the save, load and start of every servo, and the physics step of the three that move
        /// through an intermediate target.</summary>
        /// <exception cref="MissingMemberException">A patched method does not exist.</exception>
        public static void Install(Harmony harmony)
        {
            Patch(harmony, typeof(BaseServo), nameof(BaseServo.OnSave), postfix: nameof(OnSavePostfix));
            Patch(harmony, typeof(BaseServo), nameof(BaseServo.OnLoad), postfix: nameof(OnLoadPostfix));
            Patch(harmony, typeof(BaseServo), nameof(BaseServo.OnStartBeforePartAttachJoint),
                postfix: nameof(OnStartBeforePartAttachJointPostfix));
            foreach (Type type in new[] { typeof(ModuleRoboticServoPiston), typeof(ModuleRoboticServoHinge),
                typeof(ModuleRoboticRotationServo) })
            {
                Patch(harmony, type, "OnFixedUpdate", nameof(OnFixedUpdatePrefix), nameof(OnFixedUpdatePostfix));
            }
        }

        /// <summary>Patches the method <paramref name="name"/> declared by <paramref name="type"/>.</summary>
        /// <exception cref="MissingMemberException"><paramref name="type"/> does not declare it.</exception>
        private static void Patch(Harmony harmony, Type type, string name, string prefix = null, string postfix = null)
        {
            MethodInfo method = AccessTools.DeclaredMethod(type, name);
            if (method == null)
            {
                throw new MissingMemberException(type.Name, name);
            }
            harmony.Patch(method,
                prefix: prefix != null ? new HarmonyMethod(typeof(KeepDriveTarget), prefix) : null,
                postfix: postfix != null ? new HarmonyMethod(typeof(KeepDriveTarget), postfix) : null);
        }

        /// <summary>Gets the intermediate target of <paramref name="servo"/>; false for a servo without one.</summary>
        private static bool TryGet(BaseServo servo, out float value)
        {
            switch (servo)
            {
                case ModuleRoboticServoPiston piston:
                    value = piston.driveTargetPosition;
                    return true;
                case ModuleRoboticServoHinge hinge:
                    value = hinge.driveTargetAngle;
                    return true;
                case ModuleRoboticRotationServo rotation:
                    value = rotation.driveTargetAngle;
                    return true;
                default:
                    value = 0f;
                    return false;
            }
        }

        /// <summary>Sets the intermediate target of <paramref name="servo"/>, within a piston's travel; false for a
        /// servo without one.</summary>
        private static bool TrySet(BaseServo servo, float value)
        {
            switch (servo)
            {
                case ModuleRoboticServoPiston piston:
                    piston.driveTargetPosition = Mathf.Clamp(value, piston.softMinMaxExtension.x,
                        piston.softMinMaxExtension.y);
                    return true;
                case ModuleRoboticServoHinge hinge:
                    hinge.driveTargetAngle = value;
                    return true;
                case ModuleRoboticRotationServo rotation:
                    rotation.driveTargetAngle = value;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Writes the intermediate target of a started servo of a loaded vessel in flight with the part.</summary>
        private static void OnSavePostfix(BaseServo __instance, ConfigNode node)
        {
            // Same condition as KSP for the moving part's transform: a vessel that is not loaded is saved from its
            // snapshot, which keeps the value of its last load.
            if (!HighLogic.LoadedSceneIsFlight || !__instance.ServoInitComplete || __instance.vessel == null ||
                !__instance.vessel.loaded)
            {
                return;
            }
            float value;
            if (TryGet(__instance, out value))
            {
                node.SetValue(Key, value, true);
            }
        }

        /// <summary>Keeps the intermediate target found in the save until the servo starts.</summary>
        private static void OnLoadPostfix(BaseServo __instance, ConfigNode node)
        {
            float value = 0f;
            if (!HighLogic.LoadedSceneIsFlight || node == null || !node.TryGetValue(Key, ref value))
            {
                return;
            }
            Loaded.Remove(__instance);
            Loaded.Add(__instance, new StrongBox<float>(value));
        }

        /// <summary>
        /// Gives a starting servo the intermediate target it was saved with, once OnStart and OnPostStartJointInit have
        /// set theirs; a locked servo keeps its lock angle, and a servo whose motor is off follows nothing.
        /// </summary>
        private static void OnStartBeforePartAttachJointPostfix(BaseServo __instance)
        {
            StrongBox<float> saved;
            if (!HighLogic.LoadedSceneIsFlight || !Loaded.TryGetValue(__instance, out saved))
            {
                return;
            }
            Loaded.Remove(__instance);
            if (__instance.servoIsLocked || !__instance.servoMotorIsEngaged)
            {
                return;
            }
            float before;
            TryGet(__instance, out before);
            if (TrySet(__instance, saved.Value) && Log.IsDebugEnabled)
            {
                Part part = __instance.part;
                Log.Debug($"{part.partInfo?.name} ({part.persistentId}) of {part.vessel?.vesselName}: intermediate " +
                    $"target {before:0.####} given back its saved {saved.Value:0.####}");
            }
        }

        /// <summary>
        /// Keeps the intermediate target of a packed servo where it is: the traverse velocity is zero for the time of
        /// the servo's OnFixedUpdate, which still sets the joint's target from it. <paramref name="__state"/> holds the
        /// traverse velocity to put back, NaN when nothing was changed.
        /// </summary>
        private static void OnFixedUpdatePrefix(BaseServo __instance, out float __state)
        {
            __state = float.NaN;
            Part part = __instance.part;
            if (!HighLogic.LoadedSceneIsFlight || part == null || !part.packed)
            {
                return;
            }
            switch (__instance)
            {
                case ModuleRoboticServoPiston piston:
                    __state = piston.traverseVelocity;
                    piston.traverseVelocity = 0f;
                    break;
                case ModuleRoboticServoHinge hinge:
                    __state = hinge.traverseVelocity;
                    hinge.traverseVelocity = 0f;
                    break;
                case ModuleRoboticRotationServo rotation:
                    __state = rotation.traverseVelocity;
                    rotation.traverseVelocity = 0f;
                    break;
            }
        }

        /// <summary>Puts back the traverse velocity <see cref="OnFixedUpdatePrefix"/> set to zero.</summary>
        private static void OnFixedUpdatePostfix(BaseServo __instance, float __state)
        {
            if (float.IsNaN(__state))
            {
                return;
            }
            switch (__instance)
            {
                case ModuleRoboticServoPiston piston:
                    piston.traverseVelocity = __state;
                    break;
                case ModuleRoboticServoHinge hinge:
                    hinge.traverseVelocity = __state;
                    break;
                case ModuleRoboticRotationServo rotation:
                    rotation.traverseVelocity = __state;
                    break;
            }
        }
    }
}
