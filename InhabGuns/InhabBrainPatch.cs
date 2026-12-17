using HarmonyLib;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace InhabGuns
{
    [HarmonyPatch]
    public static class InhabBrainPatches
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(ChaseAction), "CalculateUtility");
            yield return AccessTools.Method(typeof(GrabAction), "CalculateUtility");
        }

        private static void Postfix(ref float __result)
        {
            __result = -1000f;
        }
    }

    [HarmonyPatch]
    public static class InhabRoutinePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(PartyPathAction), "CalculateUtility");
            yield return AccessTools.Method(typeof(PartyHouseAction), "CalculateUtility");
            yield return AccessTools.Method(typeof(HuntAction), "CalculateUtility");
            yield return AccessTools.Method(typeof(StalkAction), "CalculateUtility");
            yield return AccessTools.Method(typeof(SearchAction), "CalculateUtility");
        }

        private static void Postfix(GhostAction __instance, ref float __result)
        {
            GhostController controller = Traverse.Create(__instance).Field("_controller").GetValue<GhostController>();
            if (controller == null)
            {
                return;
            }

            InhabShooter shooter = controller.GetComponent<InhabShooter>();
            if (shooter != null && shooter.IsAlert)
            {
                __result = -1000f;
            }
        }
    }

    [HarmonyPatch]
    public static class InhabSensorsPatch
    {
        private const float VisionRange = 100f;
        private const float VisionAngle = 35f;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(GhostSensors), "CheckPointInVisionCone")]
        private static bool WiderCone(GhostSensors __instance, Vector3 worldPosition, ref bool __result)
        {
            Transform sightOrigin = Traverse.Create(__instance).Field("_sightOrigin").GetValue<Transform>();
            Vector3 toPoint = worldPosition - sightOrigin.position;
            __result = false;

            if (toPoint.sqrMagnitude < VisionRange * VisionRange)
            {
                Vector3 local = sightOrigin.InverseTransformPoint(worldPosition);
                InhabShooter shooter = __instance.GetComponent<InhabShooter>();
                float yaw = shooter != null ? shooter.ScanYaw : 0f;
                Vector3 forward = Quaternion.AngleAxis(yaw, __instance.transform.up) * __instance.transform.forward;

                if (local.z < 1f && local.z > 0f && Mathf.Abs(local.x) < 0.5f)
                {
                    __result = true;
                }
                else if (Vector3.Angle(Vector3.ProjectOnPlane(toPoint, __instance.transform.up), forward) < VisionAngle)
                {
                    __result = true;
                }
            }

            return false;
        }
    }

    [HarmonyPatch]
    public static class InhabBrainStartPatch
    {
        [HarmonyPostfix]
        [HarmonyPatch(typeof(GhostBrain), "Start")]
        private static void AttachShooter(GhostBrain __instance)
        {
            if (__instance.GetComponent<InhabShooter>() == null)
            {
                __instance.gameObject.AddComponent<InhabShooter>();
            }
        }
    }

    [HarmonyPatch]
    public static class InhabCallPatch
    {
        [HarmonyPrefix]
        [HarmonyPatch(typeof(GhostBrain), "EscalateThreatAwareness")]
        private static void QuietShout(GhostBrain __instance, GhostData.ThreatAwareness newThreatAwareness)
        {
            if (newThreatAwareness != GhostData.ThreatAwareness.IntruderConfirmed)
            {
                return;
            }

            InhabShooter shooter = __instance.GetComponent<InhabShooter>();
            if (shooter == null || shooter.TryConsumeCall())
            {
                return;
            }

            Traverse brain = Traverse.Create(__instance);
            brain.Field("_intruderConfirmedBySelf").SetValue(false);
            brain.Field("_playResponseAudio").SetValue(false);
        }
    }

    [HarmonyPatch]
    public static class InhabHelpPatch
    {
        [HarmonyPostfix]
        [HarmonyPatch(typeof(CallForHelpAction), "CalculateUtility")]
        private static void MuteRepeat(GhostAction __instance, ref float __result)
        {
            GhostController controller = Traverse.Create(__instance).Field("_controller").GetValue<GhostController>();
            if (controller == null)
            {
                return;
            }

            InhabShooter shooter = controller.GetComponent<InhabShooter>();
            if (shooter != null && shooter.HelpOnCooldown)
            {
                __result = -1000f;
            }
        }
    }
}