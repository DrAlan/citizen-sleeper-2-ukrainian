using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using PixelCrushers;
using PixelCrushers.DialogueSystem.InkSupport;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

[assembly: AssemblyVersion("0.6.1.0")]
[assembly: AssemblyInformationalVersion("0.6.1-beta.1")]
namespace CS2Ukrainian
{
    [BepInPlugin("local.cs2.ukrainian.prototype", "Citizen Sleeper 2 Ukrainian", "0.6.1")]
    public sealed class UkrainianPlugin : BaseUnityPlugin
    {
        private const string Language = "uk";
        private const string DefaultLanguage = "Default";
        private const string MainTable = "CS2_SV-TextTable";
        private const string UiTable = "CS-TextTable UI";
        private JObject ui;
        private JObject story;
        private bool activationFailed;
        private bool available;
        private DialogueSystemInkIntegration installedIntegration;
        private TextAsset addedStory;
        private FieldInfo languageIndexField;
        private int languageIndex = -1;
        private bool busy;
        private RectTransform languageMenu;
        private Button ukButton;
        private Image ukImage;
        private TextMeshProUGUI ukLabel;
        private readonly List<GameObject> stockFrames = new List<GameObject>();
        private float nextMenuCheck;
        private bool menuFailed;
        private bool menuWasSelected;
        private bool menuSelectionKnown;
        private ConfigEntry<bool> useUkrainian;
        private bool restorePending;
        private float restoreAfter;
        private float restoreDeadline;
        private int selectionRevision;

        private sealed class TablePlan
        {
            internal TextTable Table;
            internal Dictionary<int, string> Texts;
            internal bool AlreadyInstalled;
        }

        // Display-only overrides for the prefab and menu paths verified on 1.2.26.
        // No replacement runs on story text, Ink tags, dialogue actor IDs or saves.
        private sealed class LabelOverride
        {
            internal TextMeshProUGUI Label;
            internal string Before;
            internal string After;
        }

        private readonly Dictionary<string, string> displayMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, LabelOverride> displayed = new Dictionary<string, LabelOverride>();
        private TextMeshProUGUI portraitName;
        private float nextLabelCheck;
        private bool labelError;

        private void ReadDisplayMap()
        {
            JArray rules = ui["displayLabels"] as JArray;
            if (rules == null) return; // v0.4 content still works
            foreach (JToken row in rules)
            {
                string scope = (string)row["scope"];
                string before = (string)row["source"];
                string after = (string)row["translation"];
                if (!String.IsNullOrEmpty(scope) && !String.IsNullOrEmpty(before) && !String.IsNullOrEmpty(after))
                    displayMap[scope + "|" + before] = after;
            }
            Logger.LogInfo("UK display rules loaded: " + displayMap.Count);
        }

        private void ReleaseLabel(string scope)
        {
            LabelOverride previous;
            if (!displayed.TryGetValue(scope, out previous)) return;
            displayed.Remove(scope);
            if (previous.Label != null && previous.Label.text == previous.After)
                previous.Label.text = previous.Before;
        }

        private void ReleaseAllLabels()
        {
            if (displayed.Count == 0) return;
            foreach (string scope in new List<string>(displayed.Keys)) ReleaseLabel(scope);
        }

        // Dialogue can rewrite the speaker repeatedly, including on consecutive
        // lines by the same actor. Resolve the label before the Canvas rebuild.
        private bool portraitError;
        private bool updatingPortrait;
        private int lastPortraitSearchFrame = -1;

        private void OnEnable()
        {
            Canvas.preWillRenderCanvases -= RefreshPortrait;
            Canvas.preWillRenderCanvases += RefreshPortrait;
        }

        private void OnDisable()
        {
            Canvas.preWillRenderCanvases -= RefreshPortrait;
            ReleaseAllLabels();
            portraitName = null;
            lastPortraitSearchFrame = -1;
        }

        private void RefreshPortrait()
        {
            if (!available || portraitError || updatingPortrait || displayMap.Count == 0) return;
            updatingPortrait = true;
            try
            {
                if (!ukConfirmed || busy || restorePending || !useUkrainian.Value)
                {
                    ReleaseLabel("portrait");
                    return;
                }
                // Cache the component across lines. An inactive panel can become
                // visible again on the very next frame, so keep its reference.
                if (portraitName == null)
                {
                    if (PixelCrushers.DialogueSystem.DialogueManager.instance == null ||
                        !PixelCrushers.DialogueSystem.DialogueManager.isConversationActive ||
                        lastPortraitSearchFrame == Time.frameCount) return;
                    lastPortraitSearchFrame = Time.frameCount;
                    GameObject panel = GameObject.Find("Dialogue Panel/Main Panel");
                    if (panel == null) return;
                    Transform item = panel.transform.Find("Portrait Name");
                    if (item == null) return;
                    portraitName = item.GetComponent<TextMeshProUGUI>();
                }
                if (portraitName == null || !portraitName.isActiveAndEnabled) return;
                if (!ConfirmedUkrainian())
                {
                    ReleaseLabel("portrait");
                    return;
                }
                LocalizeLabel("portrait", portraitName);
            }
            catch (Exception ex)
            {
                portraitError = true;
                ReleaseLabel("portrait");
                Logger.LogWarning("UK portrait refresh stopped: " + ex);
            }
            finally
            {
                updatingPortrait = false;
            }
        }

        private void LocalizeLabel(string scope, TextMeshProUGUI label)
        {
            LabelOverride existing;
            if (displayed.TryGetValue(scope, out existing))
            {
                if (label != null && existing.Label == label && label.text == existing.After) return;
                if (label != null && existing.Label == label && label.isActiveAndEnabled && label.text == existing.Before)
                {
                    label.text = existing.After;
                    return;
                }
                ReleaseLabel(scope);
            }
            if (label == null || !label.isActiveAndEnabled) return;
            string before = label.text;
            if (String.IsNullOrEmpty(before)) return;
            string after;
            if (!displayMap.TryGetValue(scope + "|" + before.Trim(), out after) || before == after) return;
            displayed[scope] = new LabelOverride { Label = label, Before = before, After = after };
            label.text = after;
        }

        private void MenuLabel(string scope, string path)
        {
            Transform item = languageMenu.parent.Find(path);
            LocalizeLabel(scope, item == null ? null : item.GetComponent<TextMeshProUGUI>());
        }

        private bool ukConfirmed;
        private TextTable landingTable;
        private float nextTableSearch;
        private static readonly string[] LandingLanguages = { DefaultLanguage, "fr", "ja", "zh" };

        private bool ConfirmedUkrainian()
        {
            return ukConfirmed && !busy && !restorePending && useUkrainian.Value &&
                installedIntegration != null && languageIndex == 4 &&
                LocalizationManager.Instance != null &&
                LocalizationManager.Instance.GetLanguage() == Language &&
                (int)languageIndexField.GetValue(null) == languageIndex;
        }

        private void ClearDisplaySelection()
        {
            ukConfirmed = false;
            ReleaseAllLabels();
            nextLabelCheck = 0f;
        }

        // The landing FSM caches its mouse/gamepad prompt. It can write the
        // localized text itself, outside the overrides tracked by this plugin.
        // Identify the input mode by an exact table match. Leave unknown text alone.
        private void SyncLanding(bool active)
        {
            if (languageMenu == null || languageMenu.parent == null || LocalizationManager.Instance == null) return;
            Transform item = languageMenu.parent.Find("Landing Canvas/NEW GAME/Text");
            if (item == null || !item.gameObject.activeInHierarchy) return;
            TextMeshProUGUI label = item.GetComponent<TextMeshProUGUI>();
            if (label == null || !label.isActiveAndEnabled || String.IsNullOrEmpty(label.text)) return;
            string code = LocalizationManager.Instance.GetLanguage();
            if (String.IsNullOrEmpty(code) || code == "en") code = DefaultLanguage;
            if (!active && code == Language) return;
            if (code != DefaultLanguage && code != "fr" && code != "ja" && code != "zh" && code != Language) return;
            if (landingTable == null && Time.unscaledTime >= nextTableSearch)
            {
                nextTableSearch = Time.unscaledTime + 1f;
                foreach (TextTable table in Resources.FindObjectsOfTypeAll<TextTable>())
                {
                    if (table == null || table.name != UiTable) continue;
                    if (table.GetFieldName(19) != "CSUI_PRESS_TO_START" ||
                        table.GetFieldName(20) != "CSUI_CLICK_TO_START") continue;
                    landingTable = table;
                    break;
                }
            }
            if (landingTable == null || !landingTable.HasLanguage(code)) return;
            for (int id = 19; id <= 20; ++id)
            {
                string original = landingTable.GetFieldTextForLanguage(id, DefaultLanguage);
                string uk;
                if (String.IsNullOrEmpty(original) || !displayMap.TryGetValue("start|" + original, out uk)) continue;
                string seen = label.text;
                if (seen == uk)
                {
                    if (!active)
                    {
                        string restore = landingTable.GetFieldTextForLanguage(id, code);
                        if (!String.IsNullOrEmpty(restore)) label.text = restore;
                    }
                    return;
                }
                foreach (string lang in LandingLanguages)
                {
                    if (!landingTable.HasLanguage(lang)) continue;
                    if (seen != landingTable.GetFieldTextForLanguage(id, lang)) continue;
                    if (!active)
                    {
                        if (code == lang) return;
                        string nativeText = landingTable.GetFieldTextForLanguage(id, code);
                        if (!String.IsNullOrEmpty(nativeText)) label.text = nativeText;
                        return;
                    }
                    displayed["start"] = new LabelOverride { Label = label, Before = seen, After = uk };
                    label.text = uk;
                    return;
                }
            }
        }

        private void LateUpdate()
        {
            if (!available || labelError || displayMap.Count == 0 || Time.unscaledTime < nextLabelCheck) return;
            nextLabelCheck = Time.unscaledTime + 0.12f;
            try
            {
                bool active = ConfirmedUkrainian();
                if (!active)
                {
                    ReleaseAllLabels();
                    SyncLanding(false);
                    return;
                }
                if (languageMenu != null && languageMenu.parent != null && languageMenu.parent.gameObject.activeInHierarchy)
                {
                    SyncLanding(true);
                    MenuLabel("wishlist", "News Canvas/News Popup/WISHLIST/Text");
                    MenuLabel("headline", "News Canvas/News Popup/Message");
                    MenuLabel("news", "News Canvas/News Popup/Message (1)");
                }
            }
            catch (Exception ex)
            {
                labelError = true;
                ReleaseAllLabels();
                Logger.LogWarning("UK display overrides stopped. Normal translations remain active. " + ex);
            }
        }

        // Pixel Crushers keeps quest display strings outside the two TextTables.
        // Localize returned display text only. Never rename an item, write to Lua,
        // or change quest state, tracking IDs, story variables or save data.
        private static UkrainianPlugin journalOwner;
        private readonly Dictionary<string, string> journalTexts =
            new Dictionary<string, string>(StringComparer.Ordinal);
        private const string JournalPatchId = "local.cs2.ukrainian.prototype.journal";

        private HarmonyLib.Harmony journalHarmony;

        private void RemoveJournal()
        {
            if (journalOwner == this) journalOwner = null;
            if (journalHarmony == null) return;
            try { journalHarmony.UnpatchSelf(); }
            catch (Exception ex) { Logger.LogWarning("UK journal cleanup: " + ex); }
            journalHarmony = null;
        }

        private void InstallJournal()
        {
            JArray fields = ui["journal"] as JArray;
            Check(fields != null && fields.Count > 0, "Missing journal translations");
            foreach (JToken field in fields)
            {
                string key = (string)field["sourceSha256"];
                string value = (string)field["translation"];
                Check(key != null && key.Length == 64 && !String.IsNullOrEmpty(value),
                      "Invalid journal translation");
                string current;
                Check(!journalTexts.TryGetValue(key, out current) || current == value,
                      "Conflicting translations of one journal field");
                journalTexts[key] = value;
            }

            Type questLog = typeof(PixelCrushers.DialogueSystem.QuestLog);
            List<MethodInfo> targets = new List<MethodInfo>();
            foreach (MethodInfo m in questLog.GetMethods(BindingFlags.Static | BindingFlags.Public))
            {
                if (m.ReturnType != typeof(string)) continue;
                if (m.Name == "GetQuestTitle" || m.Name == "GetQuestDescription" ||
                    m.Name == "GetQuestEntry")
                    targets.Add(m);
            }
            Check(targets.Count == 4, "Unexpected QuestLog methods");
            journalHarmony = new HarmonyLib.Harmony(JournalPatchId);
            HarmonyLib.HarmonyMethod after = new HarmonyLib.HarmonyMethod(
                typeof(UkrainianPlugin).GetMethod("JournalAfter", BindingFlags.Static | BindingFlags.NonPublic));
            foreach (MethodInfo target in targets)
                journalHarmony.Patch(target, null, after);
            journalOwner = this;
            Logger.LogInfo("UK JOURNAL: " + fields.Count + " fields, " + targets.Count + " readers ready.");
        }

        private static void JournalAfter(ref string __result)
        {
            UkrainianPlugin plugin = journalOwner;
            if (plugin == null || !plugin.isActiveAndEnabled || String.IsNullOrEmpty(__result)) return;
            try
            {
                if (!plugin.ConfirmedUkrainian()) return;
                string translated;
                // The one-argument description getter can call the state-specific
                // overload. An already translated string never matches a source hash.
                if (plugin.journalTexts.TryGetValue(Hash(__result), out translated))
                    __result = translated;
            }
            catch (Exception ex)
            {
                journalOwner = null;
                plugin.Logger.LogWarning("UK JOURNAL: using original text. " + ex);
            }
        }

        private void OnDestroy()
        {
            RemoveJournal();
        }

        private void Awake()
        {
            try
            {
                string directory = Path.Combine(Path.GetDirectoryName(GetType().Assembly.Location), "translations");
                ui = TranslationData.Load(directory, false);
                story = TranslationData.Load(directory, true);
                languageIndexField = typeof(DialogueSystemInkIntegration).GetField("currentLanguage", BindingFlags.NonPublic | BindingFlags.Static);
                Check(languageIndexField != null && languageIndexField.FieldType == typeof(int), "Game Ink language field changed");
                // Preferences belong to the mod, not the game's save files.
                useUkrainian = Config.Bind<bool>("Language", "UseUkrainian", false,
                    "Restore Ukrainian at the main menu after a restart or menu reload.");
                try { ReadDisplayMap(); }
                catch (Exception labelEx)
                {
                    displayMap.Clear();
                    Logger.LogWarning("Extra labels unavailable: " + labelEx);
                }
                try { InstallJournal(); }
                catch (Exception journalEx)
                {
                    RemoveJournal();
                    Logger.LogWarning("UK JOURNAL: disabled; original journal retained. " + journalEx);
                }
                available = true;
                Logger.LogInfo("CS2 Ukrainian 0.6.1 loaded. Remembered UK=" + useUkrainian.Value);
            }
            catch (Exception ex)
            {
                Logger.LogError(ex);
            }
        }

        // Run only in the menu scene, including when its Canvas is hidden.
        // No permanent edits to a Unity asset or assembly are needed.
        private void Update()
        {
            if (!available || menuFailed || Time.unscaledTime < nextMenuCheck) return;
            nextMenuCheck = Time.unscaledTime + 0.25f;
            try
            {
                if (ukButton == null)
                {
                    foreach (RectTransform candidate in Resources.FindObjectsOfTypeAll<RectTransform>())
                    {
                        if (candidate == null || candidate.name != "Language Menu" ||
                            candidate.parent == null || candidate.parent.name != "Demo Menu" ||
                            !candidate.gameObject.scene.IsValid() || !candidate.gameObject.scene.isLoaded)
                            continue;
                        AddNativeLanguageButton(candidate);
                        break;
                    }
                }

                if (ukButton != null)
                {
                    RestoreRememberedLanguage();
                    RefreshMenuSelection();
                }
            }
            catch (Exception ex)
            {
                menuFailed = true;
                Logger.LogError("Native language menu setup failed: " + ex);
            }
        }

        private void AddNativeLanguageButton(RectTransform menu)
        {
            string[] names = { "English", "French", "Japanese", "Chinese" };
            List<Button> originals = new List<Button>();
            List<RectTransform> frames = new List<RectTransform>();
            VerticalLayoutGroup layout = menu.GetComponent<VerticalLayoutGroup>();
            Check(layout != null, "Native language list layout changed");
            Transform backTransform = menu.Find("BACK");
            Check(backTransform != null, "Native Back button not found");
            Button back = backTransform.GetComponent<Button>();
            Check(back != null, "Native Back button component missing");
            foreach (string name in names)
            {
                Transform row = menu.Find(name);
                Check(row != null, "Native language row missing: " + name);
                Button button = row.GetComponent<Button>();
                Transform frame = row.Find(name + " Slot Frame");
                Check(button != null && frame is RectTransform, "Native language row changed: " + name);
                originals.Add(button);
                frames.Add((RectTransform)frame);
            }
            TextMeshProUGUI sample = originals[0].GetComponentInChildren<TextMeshProUGUI>(true);
            Check(sample != null && sample.font != null, "Native language font is not ready");
            Check(menu.Find("Ukrainian - external mod") == null, "Another Ukrainian button already exists");

            // New, mod-owned UI object. No cloning of stock buttons or their FSMs.
            GameObject rowObject = new GameObject("Ukrainian - external mod", typeof(RectTransform),
                typeof(CanvasRenderer), typeof(Image), typeof(Button));
            rowObject.SetActive(false);
            RectTransform rect = (RectTransform)rowObject.transform;
            rect.SetParent(menu, false);
            rect.SetSiblingIndex(backTransform.GetSiblingIndex());
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = rect.anchorMin;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(((RectTransform)originals[0].transform).sizeDelta.x, 44f);

            Image image = rowObject.GetComponent<Image>();
            image.color = Color.white;
            Button buttonUk = rowObject.GetComponent<Button>();
            buttonUk.targetGraphic = image;
            buttonUk.transition = Selectable.Transition.ColorTint;
            buttonUk.onClick.AddListener(TryActivate);

            GameObject labelObject = new GameObject("Ukrainian label", typeof(RectTransform),
                typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            RectTransform labelRect = (RectTransform)labelObject.transform;
            labelRect.SetParent(rect, false);
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;
            TextMeshProUGUI label = labelObject.GetComponent<TextMeshProUGUI>();
            label.font = sample.font;
            label.fontSize = sample.fontSize;
            label.fontStyle = sample.fontStyle;
            label.color = Color.black;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            label.text = "Українська";

            // The original list has 20-unit gaps and 50-unit rows. Compact
            // those six rows to fit the new language without moving the title.
            layout.spacing = 10f;
            stockFrames.Clear();
            foreach (Button original in originals)
            {
                SetRowHeight((RectTransform)original.transform, 44f);
                // Keep the game's own handlers intact; only clear our preference.
                original.onClick.AddListener(StockLanguageClicked);
            }
            foreach (RectTransform frame in frames)
            {
                SetRowHeight(frame, 54f);
                Vector2 position = frame.anchoredPosition;
                position.y = -22f;
                frame.anchoredPosition = position;
                stockFrames.Add(frame.gameObject);
            }
            SetRowHeight((RectTransform)backTransform, 60f);

            // Standard keyboard/controller navigation via the original list.
            Button chinese = originals[3];
            Navigation n = buttonUk.navigation;
            n.mode = Navigation.Mode.Explicit;
            n.selectOnUp = chinese;
            n.selectOnDown = back;
            buttonUk.navigation = n;
            n = chinese.navigation;
            if (n.mode == Navigation.Mode.Explicit)
            {
                n.selectOnDown = buttonUk;
                chinese.navigation = n;
            }
            n = back.navigation;
            if (n.mode == Navigation.Mode.Explicit)
            {
                n.selectOnUp = buttonUk;
                back.navigation = n;
            }

            ClearDisplaySelection();
            landingTable = null;
            nextTableSearch = 0f;
            languageMenu = menu;
            ukButton = buttonUk;
            ukImage = image;
            ukLabel = label;
            menuSelectionKnown = false;
            restorePending = useUkrainian.Value;
            restoreAfter = Time.unscaledTime + 0.25f;
            restoreDeadline = Time.unscaledTime + 20f;
            if (restorePending) Logger.LogInfo("UK RESTORE: waiting for rebuilt main menu and initialized Ink.");
            rowObject.SetActive(true);
            LayoutRebuilder.MarkLayoutForRebuild(menu);
            Logger.LogInfo("NATIVE MENU: added fifth button Ukrainian; English, French, Japanese and Chinese retained.");
        }

        private static void SetRowHeight(RectTransform rect, float height)
        {
            Vector2 size = rect.sizeDelta;
            size.y = height;
            rect.sizeDelta = size;
        }

        private void RefreshMenuSelection()
        {
            if (LocalizationManager.Instance == null || languageMenu == null) return;
            bool selected = ConfirmedUkrainian();
            if (!menuSelectionKnown || selected != menuWasSelected)
            {
                menuSelectionKnown = true;
                menuWasSelected = selected;
                ukImage.color = selected ? new Color(1f, 0.85f, 0.02f, 1f) : Color.white;
                ukLabel.text = activationFailed ? "Помилка • LogOutput.log" : selected ? "Українська (активна)" : "Українська";
            }
            if (selected)
            {
                // The game's four-state FSM has no uk event. Its stock
                // selection frames must not claim a different active language.
                foreach (GameObject frame in stockFrames)
                    if (frame != null && frame.activeSelf) frame.SetActive(false);
            }
            ukButton.interactable = !busy;
        }

        private void SavePreference(bool selected)
        {
            try
            {
                if (useUkrainian.Value != selected)
                {
                    useUkrainian.Value = selected;
                    Config.Save();
                }
                Logger.LogInfo("UK PREFERENCE: UseUkrainian=" + selected);
            }
            catch (Exception ex)
            {
                Logger.LogWarning("UK preference could not be saved: " + ex);
            }
        }

        private void StockLanguageClicked()
        {
            activationFailed = menuSelectionKnown = false;
            selectionRevision++;
            restorePending = false;
            ClearDisplaySelection();
            SavePreference(false);
        }

        private bool MainMenuVisible()
        {
            if (languageMenu == null || languageMenu.parent == null ||
                !languageMenu.parent.gameObject.activeInHierarchy)
                return false;
            // These are menu-only canvases. Never switch in a gameplay conversation.
            string[] names = { "Landing Canvas", "Menu Canvas", "Language Menu",
                "Slot Menu", "Warning Menu", "Difficulty Menu", "Character Select Canvas" };
            foreach (string name in names)
            {
                Transform item = languageMenu.parent.Find(name);
                if (item == null || !item.gameObject.activeInHierarchy) continue;
                Canvas canvas = item.GetComponent<Canvas>();
                if (canvas != null && canvas.enabled) return true;
            }
            return false;
        }

        private DialogueSystemInkIntegration FindReadyIntegration()
        {
            DialogueSystemInkIntegration integration = DialogueSystemInkIntegration.instance;
            if (integration == null && PixelCrushers.DialogueSystem.DialogueManager.instance != null)
                integration = PixelCrushers.DialogueSystem.DialogueManager.instance.GetComponent<DialogueSystemInkIntegration>();
            return integration != null && integration.stories != null ? integration : null;
        }

        private void RestoreRememberedLanguage()
        {
            if (!restorePending || busy || Time.unscaledTime < restoreAfter) return;
            if (!useUkrainian.Value || Time.unscaledTime > restoreDeadline)
            {
                restorePending = false;
                Logger.LogInfo("UK RESTORE: canceled or menu readiness timed out; select manually if needed.");
                return;
            }
            if (!MainMenuVisible() || LocalizationManager.Instance == null ||
                PixelCrushers.DialogueSystem.DialogueManager.instance == null ||
                PixelCrushers.DialogueSystem.DialogueManager.isConversationActive ||
                FindReadyIntegration() == null)
                return;
            restorePending = false;
            Logger.LogInfo("UK RESTORE: applying remembered preference in main menu.");
            ActivateUkrainian();
        }

        private void TryActivate()
        {
            Logger.LogInfo("UK BUTTON CLICKED (busy=" + busy + ")");
            restorePending = false;
            if (busy) return;
            selectionRevision++;
            ActivateUkrainian();
        }

        private void ReportFailure(Exception ex)
        {
            busy = restorePending = ukConfirmed = false;
            activationFailed = true;
            menuSelectionKnown = false;
            SavePreference(false);
            Logger.LogError(ex);
        }

        private void ActivateUkrainian()
        {
            if (busy) return;
            activationFailed = menuSelectionKnown = false;
            ClearDisplaySelection();
            try
            {
                Check(LocalizationManager.Instance != null, "LocalizationManager is not ready");
                DialogueSystemInkIntegration integration = FindReadyIntegration();
                Check(integration != null, "Ink integration is not ready; retry at the main menu");
                Logger.LogInfo("UK REQUEST: Ink instance=" + integration.GetInstanceID() +
                    "; language=" + LocalizationManager.Instance.GetLanguage() +
                    "; Ink index=" + languageIndexField.GetValue(null));
                bool changed = Prepare(integration);
                if (!changed && LocalizationManager.Instance.GetLanguage() == Language &&
                    (int)languageIndexField.GetValue(null) == languageIndex)
                {
                    Logger.LogInfo("UK ACTIVE: already selected, no story reset required.");
                    SavePreference(true);
                    ukConfirmed = true;
                    return;
                }
                // This game's Ink coroutine recognizes the existing four codes.
                // For an unrecognized code it retains the current index.
                // Set the newly appended fifth index
                // before asking the normal game localization coordinator to select uk.
                languageIndexField.SetValue(null, languageIndex);
                LocalizationManager.Instance.SetLanguage(Language);
                busy = true;
                StartCoroutine(VerifyLanguage(selectionRevision));
            }
            catch (Exception ex)
            {
                ReportFailure(ex);
            }
        }

        private IEnumerator VerifyLanguage(int revision)
        {
            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();
            if (revision != selectionRevision)
            {
                busy = false;
                Logger.LogInfo("UK verification canceled by a later language selection.");
                yield break;
            }
            try
            {
                string actual = LocalizationManager.Instance.GetLanguage();
                int index = (int)languageIndexField.GetValue(null);
                Check(actual == Language && index == languageIndex, "Selected language did not remain uk");
                Logger.LogInfo("UK ACTIVE: LocalizationManager.GetLanguage()=" + actual + "; Ink currentLanguage=" + index);
                SavePreference(true);
                ukConfirmed = true;
            }
            catch (Exception ex)
            {
                ReportFailure(ex);
            }
            finally
            {
                busy = false;
            }
        }

        private bool Prepare(DialogueSystemInkIntegration integration)
        {
            List<TextAsset> originals = integration.inkJSONLocalizationAssets;
            Check(originals != null && (originals.Count == 4 || originals.Count == 5),
                "Unexpected number of Ink language assets");
            Check(originals[0] != null, "English Ink resource is missing");

            // TextTable assets survive some scene changes even when Ink is
            // destroyed and re-created. Track those lifecycles separately.
            bool attachStory = originals.Count == 4;
            if (!attachStory)
                Check(addedStory != null && originals[4] == addedStory,
                    "The fifth Ink slot belongs to a different language or mod");

            bool changed = attachStory || installedIntegration != integration;
            string englishJson = originals[0].text.TrimStart(new char[] { '\uFEFF' });
            Check(Hash(englishJson) == (string)story["englishStorySha256"], "English story changed; patch is not for this version");

            // Validate all resources before mutation. A correctly populated
            // existing uk table is accepted; a conflicting uk table is not.
            List<TablePlan> plans = PlanTables();
            TextAsset candidate = addedStory;
            if (attachStory && candidate == null)
            {
                string localizedJson = TranslationData.BuildStory(story, englishJson);
                candidate = new TextAsset(localizedJson);
                candidate.name = originals[0].name;
            }

            foreach (TablePlan plan in plans)
            {
                if (plan.AlreadyInstalled)
                {
                    Logger.LogInfo("REUSED UK TABLE: " + plan.Table.name +
                        " (" + plan.Texts.Count + " validated entries)");
                    continue;
                }
                plan.Table.AddLanguage(Language);
                Check(plan.Table.HasLanguage(Language), "Could not register uk in " + plan.Table.name);
                Check(plan.Table.GetLanguageID(Language) == 4, "Unexpected new TextTable language ID");
                foreach (KeyValuePair<int, string> entry in plan.Texts)
                    plan.Table.SetFieldTextForLanguage(entry.Key, Language, entry.Value);
                changed = true;
                Logger.LogInfo("Registered independent uk language in " + plan.Table.name +
                               " with " + plan.Texts.Count + " entries (English fallback for missing translations).");
            }

            if (attachStory)
            {
                originals.Add(candidate);
                Logger.LogInfo("ATTACHED UK STORY: Ink instance=" + integration.GetInstanceID() +
                    "; fifth asset restored, all four original assets retained.");
            }
            else
            {
                Logger.LogInfo("REUSED UK STORY: Ink instance=" + integration.GetInstanceID());
            }
            languageIndex = 4;
            installedIntegration = integration;
            addedStory = candidate;
            Check(originals.Count == 5 && originals[languageIndex] == addedStory,
                "Unexpected appended story index");
            return changed;
        }

        private List<TablePlan> PlanTables()
        {
            TextTable[] tables = Resources.FindObjectsOfTypeAll<TextTable>();
            List<TablePlan> result = new List<TablePlan>();
            HashSet<string> foundTables = new HashSet<string>();
            JArray patches = (JArray)ui["patches"];
            Check(patches != null, "External UI patch array missing");
            HashSet<string> validKeys = new HashSet<string>();

            foreach (TextTable table in tables)
            {
                if (table == null || (table.name != MainTable && table.name != UiTable))
                    continue;
                bool alreadyInstalled = table.HasLanguage(Language);
                if (alreadyInstalled)
                    Check(table.GetLanguageID(Language) == 4, "Existing uk table has an unexpected language ID: " + table.name);
                Check(table.GetLanguageID(DefaultLanguage) == 0, "Default language ID changed");
                // Names are NOT unique in the shipped tables. Field IDs are.
                Dictionary<int, string> values = new Dictionary<int, string>();
                foreach (int fieldId in table.GetFieldIDs())
                    values.Add(fieldId, table.GetFieldTextForLanguage(fieldId, DefaultLanguage) ?? "");
                Logger.LogInfo("Validated " + values.Count + " unique field IDs in " + table.name);
                foreach (JToken patch in patches)
                {
                    if ((string)patch["table"] != table.name) continue;
                    int fieldId = (int)patch["fieldId"];
                    string key = (string)patch["key"];
                    string translation = (string)patch["translation"];
                    Check(values.ContainsKey(fieldId) && table.GetFieldName(fieldId) == key,
                          "Missing or changed UI field ID in " + table.name + ": " + fieldId + " (" + key + ")");
                    string source = values[fieldId];
                    Check(Hash(source) == (string)patch["sourceSha256"], "Original text changed for " + key);
                    Check(!String.IsNullOrEmpty(translation), "Empty translation");
                    values[fieldId] = translation;
                    validKeys.Add(table.name + "|" + fieldId);
                }
                if (alreadyInstalled)
                {
                    foreach (KeyValuePair<int, string> entry in values)
                    {
                        string actual = table.GetFieldTextForLanguage(entry.Key, Language) ?? "";
                        Check(String.Equals(actual, entry.Value, StringComparison.Ordinal),
                            "Existing uk text differs from this patch in " + table.name + " ID " + entry.Key);
                    }
                }
                result.Add(new TablePlan { Table = table, Texts = values, AlreadyInstalled = alreadyInstalled });
                foundTables.Add(table.name);
            }
            Check(foundTables.Contains(MainTable) && foundTables.Contains(UiTable), "Both TextTables are not loaded yet");
            Check(validKeys.Count == patches.Count, "One or more UI patches did not match any table field");
            return result;
        }

        private static string Hash(string value) { return TranslationData.Hash(value); }
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
