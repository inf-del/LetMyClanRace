using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using System;
using System.Reflection;
using UnityEngine;

namespace LetMyClanRace
{
    [BepInPlugin("tin.letmyclanrace", "Let My Clan Race", "1.0.1")]
    public class LetMyClanRacePlugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;

        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<bool> RacingOnlyVisualRefresh;

        private Harmony harmony;

        private void Awake()
        {
            Log = Logger;

            Enabled = Config.Bind(
                "General",
                "Enabled",
                true,
                "Enable the clan display fix."
            );

            RacingOnlyVisualRefresh = Config.Bind(
                "General",
                "RacingOnlyVisualRefresh",
                true,
                "Only force visual refreshes while in racing instances. Group data is still preserved everywhere."
            );

            Log.LogWarning("Boolshit Clan Rights Detected - Loading fix for Identity Crisis: Racing Edition.");

            harmony = new Harmony("tin.letmyclanrace");
            harmony.PatchAll();

            Log.LogInfo("Badge of Shame Restored, Happy Competitive Racing.");
        }

        private void OnDestroy()
        {
            harmony?.UnpatchSelf();
        }

        internal static bool IsEnabled()
        {
            return Enabled != null && Enabled.Value;
        }

        internal static bool ShouldVisualRefresh()
        {
            if (!IsEnabled())
                return false;

            if (RacingOnlyVisualRefresh != null && RacingOnlyVisualRefresh.Value)
            {
                try
                {
                    return MainStreetMMOClient.pInstance != null &&
                           MainStreetMMOClient.pInstance.IsLevelRacing();
                }
                catch
                {
                    return false;
                }
            }

            return true;
        }
    }

    internal static class ClanRaceHelpers
    {
        private static readonly FieldInfo GroupField =
            AccessTools.Field(typeof(MMOAvatar), "mGroup");

        internal static Group GetStoredGroup(MMOAvatar avatar)
        {
            if (avatar == null || GroupField == null)
                return null;

            try
            {
                return GroupField.GetValue(avatar) as Group;
            }
            catch
            {
                return null;
            }
        }

        internal static void SetStoredGroup(MMOAvatar avatar, Group group)
        {
            if (avatar == null || group == null || GroupField == null)
                return;

            try
            {
                GroupField.SetValue(avatar, group);
            }
            catch (Exception ex)
            {
                LetMyClanRacePlugin.Log?.LogWarning("Could not store MMOAvatar.mGroup: " + ex.Message);
            }
        }

        internal static Group GetBestGroup(MMOAvatar avatar, AvatarData incomingAvatarData = null)
        {
            if (avatar == null)
                return null;

            Group group = GetStoredGroup(avatar);
            if (group != null)
                return group;

            try
            {
                if (incomingAvatarData != null && incomingAvatarData._Group != null)
                    return incomingAvatarData._Group;
            }
            catch
            {
            }

            try
            {
                if (avatar.pAvatarData != null &&
                    avatar.pAvatarData.mInstance != null &&
                    avatar.pAvatarData.mInstance._Group != null)
                {
                    return avatar.pAvatarData.mInstance._Group;
                }
            }
            catch
            {
            }

            return null;
        }

        internal static bool GroupNameHasText(GameObject avatarObject)
        {
            if (avatarObject == null)
                return false;

            Transform groupNameObj = AvatarData.GetGroupNameObj(avatarObject);
            if (groupNameObj == null)
                return false;

            ObNGUI_Proxy proxy = groupNameObj.GetComponent<ObNGUI_Proxy>();
            if (proxy == null)
                return false;

            return !string.IsNullOrEmpty(proxy.GetText());
        }

        internal static void ApplyGroupDisplay(MMOAvatar avatar, Group group, string reason)
        {
            if (avatar == null || group == null)
                return;

            try
            {
                SetStoredGroup(avatar, group);

                if (avatar.pAvatarData == null || avatar.pAvatarData.mAvatar == null)
                    return;

                AvatarData.SetGroupName(avatar.pAvatarData.mAvatar, group);

                if (LetMyClanRacePlugin.ShouldVisualRefresh())
                {
                    AvAvatarController controller = avatar.gameObject.GetComponent<AvAvatarController>();
                    if (controller != null)
                    {
                        controller.UpdateDisplayName(controller.pPlayerMounted, true);
                    }
                }
            }
            catch (Exception ex)
            {
                LetMyClanRacePlugin.Log?.LogWarning(
                    "Failed to apply clan display during " + reason + ": " + ex.Message
                );
            }
        }
    }

    // Fixes the obvious 'vanilla' issue:
    // GroupsEventHandler receives a group and applies the name, but UpdateDisplayName checks mGroup != null.
    [HarmonyPatch(typeof(MMOAvatar), "GroupsEventHandler")]
    internal static class MMOAvatar_GroupsEventHandler_Patch
    {
        private static void Postfix(
            MMOAvatar __instance,
            WsServiceType inType,
            WsServiceEvent inEvent,
            float inProgress,
            object inObject,
            object inUserData)
        {
            if (!LetMyClanRacePlugin.IsEnabled())
                return;

            if (__instance == null || inEvent != WsServiceEvent.COMPLETE)
                return;

            GetGroupsResult result = inObject as GetGroupsResult;
            if (result == null || !result.Success || result.Groups == null || result.Groups.Length == 0)
                return;

            Group group = result.Groups[0];
            if (group == null)
                return;

            Group.AddGroup(group);
            ClanRaceHelpers.ApplyGroupDisplay(__instance, group, "GroupsEventHandler");
        }
    }

    // Keeps mGroup synced when vanilla SetGroup is called.
    [HarmonyPatch(typeof(MMOAvatar), "SetGroup")]
    internal static class MMOAvatar_SetGroup_Patch
    {
        private static void Postfix(MMOAvatar __instance, Group inGroup)
        {
            if (!LetMyClanRacePlugin.IsEnabled())
                return;

            if (__instance == null || inGroup == null)
                return;

            ClanRaceHelpers.ApplyGroupDisplay(__instance, inGroup, "SetGroup");
        }
    }

    // Prevents MMOAvatar.Load from wiping avatarData._Group with a null mGroup.
    [HarmonyPatch(typeof(MMOAvatar), "Load", new Type[] { typeof(AvatarData), typeof(bool) })]
    internal static class MMOAvatar_Load_Patch
    {
        private static void Prefix(MMOAvatar __instance, AvatarData avatarData, bool reload)
        {
            if (!LetMyClanRacePlugin.IsEnabled())
                return;

            Group group = ClanRaceHelpers.GetBestGroup(__instance, avatarData);
            if (group != null)
            {
                ClanRaceHelpers.SetStoredGroup(__instance, group);
            }
        }

        private static void Postfix(MMOAvatar __instance, AvatarData avatarData, bool reload)
        {
            if (!LetMyClanRacePlugin.IsEnabled())
                return;

            Group group = ClanRaceHelpers.GetBestGroup(__instance, avatarData);
            if (group != null)
            {
                ClanRaceHelpers.ApplyGroupDisplay(__instance, group, "Load");
            }
        }
    }

    // Catches avatar prep when group data exists but display refresh happens before it is even visible.
    [HarmonyPatch(typeof(MMOAvatar), "PrepareForLoading")]
    internal static class MMOAvatar_PrepareForLoading_Patch
    {
        private static void Prefix(MMOAvatar __instance, AvatarData avatarData, bool reload)
        {
            if (!LetMyClanRacePlugin.IsEnabled())
                return;

            Group group = ClanRaceHelpers.GetBestGroup(__instance, avatarData);
            if (group != null)
            {
                ClanRaceHelpers.SetStoredGroup(__instance, group);
            }
        }

        private static void Postfix(MMOAvatar __instance, AvatarData avatarData, bool reload)
        {
            if (!LetMyClanRacePlugin.IsEnabled())
                return;

            Group group = ClanRaceHelpers.GetBestGroup(__instance, avatarData);
            if (group != null)
            {
                ClanRaceHelpers.ApplyGroupDisplay(__instance, group, "PrepareForLoading");
            }
        }
    }

    // Safety net! Do not edit:
    // If GroupName already has text, do not let UpdateDisplayName(..., false) hide it.
    [HarmonyPatch(typeof(AvAvatarController), "UpdateDisplayName")]
    internal static class AvAvatarController_UpdateDisplayName_Patch
    {
        private static void Prefix(AvAvatarController __instance, bool offsetMount, ref bool hasGroup)
        {
            if (!LetMyClanRacePlugin.IsEnabled())
                return;

            if (__instance == null || __instance.gameObject == null)
                return;

            if (hasGroup)
                return;

            if (ClanRaceHelpers.GroupNameHasText(__instance.gameObject))
            {
                hasGroup = true;
            }
        }
    }
}