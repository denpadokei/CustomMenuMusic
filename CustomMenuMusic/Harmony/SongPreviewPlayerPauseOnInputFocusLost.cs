using CustomMenuMusic.Configuration;
using HarmonyLib;

namespace CustomMenuMusic.Harmony
{
    [HarmonyPatch(typeof(SongPreviewPlayerPauseOnInputFocusLost), nameof(SongPreviewPlayerPauseOnInputFocusLost.HandleSystemStateChange))]
    public class SongPreviewPlayerPauseOnInputFocusLostHandleSystemStateChangePatch
    {
        public static bool Prefix(XRSystemEventType eventType)
        {
            // Keep the vanilla preview paused while the custom menu music is active.
            return eventType != XRSystemEventType.InputFocusAcquired || !PluginConfig.Instance.GrobalActiveSound;
        }
    }
}
