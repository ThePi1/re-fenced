using BepInEx;
using BepInEx.Logging;
using ReFenced.Client.Patches;

namespace ReFenced.Client
{
    /// <summary>
    /// The client part of Re-Fenced. Every player installs it, Fika hosts and clients alike.
    /// It shows rep changes, corrects the post-raid breakdown, applies the kill penalties from level 6 up
    /// and adds the "Reroll Scav" button. Fence's stock and the rep rules themselves live on the server.
    /// </summary>
    [BepInPlugin("com.thepi1.refenced", "Re-Fenced", "0.1.0")]
    public class Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;

        private void Awake()
        {
            Log = Logger;
            new KillPenaltyPatch().Enable();
            new RepMessagePatch().Enable();
            new StatisticsPatch().Enable();
            new SellAllPatch().Enable();
            new RerollButtonPatch().Enable();
            Log.LogInfo("Re-Fenced client loaded");
        }
    }
}
