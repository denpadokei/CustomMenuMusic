using CustomMenuMusic.Configuration;
using HarmonyLib;

namespace CustomMenuMusic.Harmony
{
    [HarmonyPatch(typeof(SongPreviewPlayerPauseOnInputFocusLost), nameof(SongPreviewPlayerPauseOnInputFocusLost.HandleSystemStateChange))]
    public class SongPreviewPlayerPauseOnInputFocusLostHandleSystemStateChangePatch
    {
        public static bool Prefix(XRSystemEventType eventType)
        {
            // Block only the pause on focus lost while the custom menu music should keep playing.
            return eventType != XRSystemEventType.InputFocusLost || !PluginConfig.Instance.GrobalActiveSound;
        }
    }
}
