using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Comfort.Common;
using EFT;
using EFT.Communications;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.Matchmaker;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using SPT.Common.Http;
using SPT.Reflection.Patching;
using UnityEngine;

namespace ReFenced.Client.Patches
{
    /// <summary>Adds the "Reroll Scav" button to the PMC / Scav choice screen (Q27).</summary>
    internal class RerollButtonPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(
                typeof(MatchMakerSideSelectionScreen),
                nameof(MatchMakerSideSelectionScreen.Show),
                new[] { typeof(IEftSession), typeof(RaidSettings), typeof(IHealthController), typeof(InventoryController) }
            );

        [PatchPostfix]
        private static void Postfix(MatchMakerSideSelectionScreen __instance, IEftSession session)
        {
            try
            {
                RerollButton.Attach(__instance, session);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"Could not add the Reroll Scav button: {ex}");
            }
        }
    }

    /// <summary>
    /// The button: a copy of the screen's own button, kept under the Scav choice.
    /// The first click asks for confirmation with the price; a second click within a few seconds pays and rerolls.
    /// </summary>
    internal class RerollButton : MonoBehaviour
    {
        private const string Action = "ReFencedRerollScav";
        private const float ConfirmSeconds = 4f;

        private MatchMakerSideSelectionScreen _screen;
        private IEftSession _session;
        private DefaultUIButton _button;
        private RectTransform _rect;
        private RectTransform _anchor;
        private RerollInfo _info;
        private float _infoAt;
        private float _confirmUntil;
        private bool _busy;
        private string _shownText;

        public static void Attach(MatchMakerSideSelectionScreen screen, IEftSession session)
        {
            var button = screen.GetComponentInChildren<RerollButton>(true);
            if (button == null)
            {
                var template = screen._nextButton;
                var copy = Instantiate(template.gameObject, screen.transform, false);
                copy.name = "ReFencedRerollScav";
                button = copy.AddComponent<RerollButton>();
                button._button = copy.GetComponent<DefaultUIButton>();
                button._rect = (RectTransform)copy.transform;
                button._rect.pivot = new Vector2(0.5f, 1f);
                button._button.OnClick.AddListener(button.Click);
            }

            button._screen = screen;
            button._session = session;
            button._anchor = (RectTransform)screen._savagesButton.transform;
            button._confirmUntil = 0;
            button.gameObject.SetActive(true);
            button.FetchInfo();
        }

        private void FetchInfo()
        {
            _info = Server.Get<RerollInfo>("/refenced/scav/reroll-info");
            _infoAt = Time.realtimeSinceStartup;
            _shownText = null;
        }

        private long CooldownLeft => _info == null ? 0 : Math.Max(0, _info.CooldownSeconds - (long)(Time.realtimeSinceStartup - _infoAt));

        private void LateUpdate()
        {
            if (_anchor != null)
            {
                // Just below the Scav choice, wherever the screen's layout put it
                var corners = new Vector3[4];
                _anchor.GetWorldCorners(corners);
                _rect.position = new Vector3((corners[0].x + corners[3].x) / 2, corners[0].y - 12 * _rect.lossyScale.y, _rect.position.z);
            }

            var text = Text();
            if (text != _shownText)
            {
                _shownText = text;
                _button.SetRawText(text, (int)Math.Max(14, _button._headerLabel != null ? _button._headerLabel.fontSize : 18));
                _button.Interactable = !_busy && _info != null && CooldownLeft == 0;
            }
        }

        private string Text()
        {
            if (_busy)
            {
                return "REROLLING...";
            }

            if (_info == null)
            {
                return "REROLL SCAV";
            }

            var cooldown = CooldownLeft;
            if (cooldown > 0)
            {
                return $"REROLL IN {cooldown / 60}:{cooldown % 60:00}";
            }

            return Time.realtimeSinceStartup < _confirmUntil
                ? $"CONFIRM: {Server.Roubles(_info.Cost)} ₽"
                : $"REROLL SCAV ({Server.Roubles(_info.Cost)} ₽)";
        }

        private void Click()
        {
            if (_busy || _info == null || CooldownLeft > 0)
            {
                return;
            }

            if (Time.realtimeSinceStartup >= _confirmUntil)
            {
                _confirmUntil = Time.realtimeSinceStartup + ConfirmSeconds;
                return;
            }

            _confirmUntil = 0;
            Log(Reroll());
        }

        private async Task Reroll()
        {
            _busy = true;
            try
            {
                var backend = (ClientBackendSession)_session;
                var done = new TaskCompletionSource<IResult>();
                backend.SendOperationRightNow(new { Action }, done.SetResult);
                var result = await done.Task;
                if (result == null || result.Failed)
                {
                    NotificationManager.DisplayWarningNotification(
                        string.IsNullOrEmpty(result?.Error) ? "Fence couldn't find you another Scav." : result.Error
                    );
                    return;
                }

                var scav = await LoadScav(backend);
                if (scav == null)
                {
                    NotificationManager.DisplayWarningNotification("Rerolled, but the new Scav didn't load: reopen this screen to see it.");
                    return;
                }

                Traverse.Create(_screen).Field("_savageProfile").SetValue(scav);
                Log(_screen._savageModelView.Show(scav, null, () => { }, 5f));
                NotificationManager.DisplayMessageNotification("Fence found you a new Scav.");
            }
            finally
            {
                _busy = false;
                FetchInfo();
            }
        }

        private static void Log(Task task) =>
            task.ContinueWith(t => Plugin.Log.LogError($"Reroll failed: {t.Exception}"), TaskContinuationOptions.OnlyOnFaulted);

        /// <summary>
        /// Loads the new Scav from the server and swaps it into the session's profile list.
        /// Only the Scav is replaced: the PMC profile object stays, so nothing holding it goes stale.
        /// </summary>
        private static async Task<Profile> LoadScav(ClientBackendSession backend)
        {
            var json = await RequestHandler.GetJsonAsync("/client/game/profile/list");
            var data = JObject.Parse(json)["data"] as JArray;
            var token = data?.FirstOrDefault(p => string.Equals((string)p["Info"]?["Side"], "Savage", StringComparison.OrdinalIgnoreCase));
            if (token == null)
            {
                return null;
            }

            var scav = new Profile(token.ToString().ParseJsonTo<ProfileDescriptor>());
            var old = backend.ProfileOfPet;
            backend.AllProfiles = backend.AllProfiles.Select(p => p == old ? scav : p).ToArray();
            return backend.ProfileOfPet == scav ? scav : null;
        }
    }
}
