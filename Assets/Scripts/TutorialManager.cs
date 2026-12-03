using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public enum TutorialAction { Move, Jump, Shoot, SwitchWeapon, Pause }

[System.Serializable]
public class TutorialStep
{
    [Tooltip("Text shown on screen. Use {ActionName} to show the current key, e.g. {Jump}, {Move:left}, {ShootUp}, {Weapon1}")]
    [TextArea(1, 3)] public string message;
    [Tooltip("The action that makes this message disappear")]
    public TutorialAction action;
}

[System.Serializable]
public class WeaponTutorial
{
    [Tooltip("The message appears when this weapon is picked up: 1 = weapon 1, 2 = weapon 2, ...")]
    [Min(1)] public int weaponSlot = 1;
    [Tooltip("Text shown on screen. It disappears when the player shoots with this weapon. Use {ActionName} to show the current key, e.g. {Weapon2}")]
    [TextArea(1, 3)] public string message;
}

public class TutorialManager : MonoBehaviour
{
    const int MenuSceneIndex = 0;
    const int MaxWeaponSlots = 9;

    class Entry
    {
        public string message;
        public System.Func<bool> isAvailable, isDone;
    }

    [Tooltip("If empty, the TextMeshPro on this object is used")]
    [SerializeField] TextMeshProUGUI tutorialText;
    [Tooltip("Basic steps, shown only in the first level played. Steps available from the start are shown in this order. A step that becomes available later (e.g. Shoot after picking up a weapon) is shown first, then the interrupted one comes back")]
    [SerializeField] TutorialStep[] steps;
    [Tooltip("One message per weapon, shown when that weapon is picked up, in any level. Weapons collected in previous levels don't show it again")]
    [SerializeField] WeaponTutorial[] weaponTutorials;

    [Header("Timing")]
    [Tooltip("Fade in / fade out duration in seconds")]
    [SerializeField] float fadeTime = 0.3f;
    [Tooltip("Pause in seconds after a completed message, before the next one")]
    [SerializeField] float delayBetween = 0.5f;

    static readonly Regex KeyToken = new Regex(@"\{([\w/]+)(?::(\w+))?\}");

    static readonly HashSet<TutorialAction> completed = new HashSet<TutorialAction>();
    static readonly HashSet<int> usedWeapons = new HashSet<int>();
    static int lastLevel = -1;

    readonly List<Entry> entries = new List<Entry>();
    readonly List<Entry> pending = new List<Entry>();
    readonly HashSet<Entry> unlocked = new HashSet<Entry>();

    public static void Notify(TutorialAction action) => completed.Add(action);
    public static void NotifyWeaponUsed(int weaponSlot) => usedWeapons.Add(weaponSlot);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetProgress()
    {
        ClearProgress();
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static void ClearProgress()
    {
        completed.Clear();
        usedWeapons.Clear();
        lastLevel = -1;
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.buildIndex == MenuSceneIndex)
        {
            ClearProgress();
            return;
        }

        if (lastLevel != -1 && scene.buildIndex != lastLevel)
        {
            completed.UnionWith((TutorialAction[])System.Enum.GetValues(typeof(TutorialAction)));
            for (int slot = 1; slot <= MaxWeaponSlots; slot++)
                if (HasWeapon(slot)) usedWeapons.Add(slot);
        }
        lastLevel = scene.buildIndex;
    }

    void Start()
    {
        if (tutorialText == null) tutorialText = GetComponent<TextMeshProUGUI>();
        if (tutorialText == null) return;

        foreach (TutorialStep step in steps)
            entries.Add(new Entry { message = step.message, isAvailable = () => IsAvailable(step.action), isDone = () => completed.Contains(step.action) });
        foreach (WeaponTutorial weapon in weaponTutorials)
            entries.Add(new Entry { message = weapon.message, isAvailable = () => HasWeapon(weapon.weaponSlot), isDone = () => usedWeapons.Contains(weapon.weaponSlot) });

        tutorialText.alpha = 0f;
        StartCoroutine(Run());
    }

    IEnumerator Run()
    {
        bool firstCheck = true;
        Entry shown = null;

        while (true)
        {
            UpdatePending(firstCheck);
            firstCheck = false;
            Entry next = pending.Count > 0 ? pending[0] : null;

            if (next != shown)
            {
                if (shown != null)
                {
                    bool wasCompleted = shown.isDone();
                    yield return Fade(0f);
                    if (wasCompleted) yield return new WaitForSecondsRealtime(delayBetween);
                }

                shown = next;
                if (shown != null)
                {
                    tutorialText.text = FormatMessage(shown.message);
                    yield return Fade(1f);
                }
                continue;
            }

            if (shown != null) tutorialText.text = FormatMessage(shown.message);
            else if (entries.All(entry => entry.isDone())) yield break;

            yield return null;
        }
    }

    void UpdatePending(bool firstCheck)
    {
        pending.RemoveAll(entry => entry.isDone());

        List<Entry> newEntries = entries
            .Where(entry => !unlocked.Contains(entry) && !entry.isDone() && entry.isAvailable())
            .ToList();
        if (newEntries.Count == 0) return;

        unlocked.UnionWith(newEntries);
        if (firstCheck) pending.AddRange(newEntries);
        else pending.InsertRange(0, newEntries);
    }

    static bool HasWeapon(int weaponSlot) => InventoryManager.Instance != null && InventoryManager.Instance.HasWeaponInSlot(weaponSlot);

    static bool IsAvailable(TutorialAction action)
    {
        InventoryManager inventory = InventoryManager.Instance;
        return action switch
        {
            TutorialAction.Shoot => inventory != null && inventory.HasWeapon,
            TutorialAction.SwitchWeapon => inventory != null && inventory.WeaponCount >= 2,
            _ => true
        };
    }

    static string FormatMessage(string message)
    {
        if (string.IsNullOrEmpty(message)) return message;
        return KeyToken.Replace(message, match => KeyName(match.Groups[1].Value, match.Groups[2].Value));
    }

    static string KeyName(string actionName, string part)
    {
        if (InputSystem.actions == null) return "?";
        InputAction action = InputSystem.actions.FindAction(actionName.Contains("/") ? actionName : "Player/" + actionName);
        if (action == null) return "?";

        int index = OptionsPanel.FindKeyboardBinding(action, part);
        return index >= 0 ? action.GetBindingDisplayString(index) : "?";
    }

    IEnumerator Fade(float target)
    {
        float start = tutorialText.alpha;
        float t = 0f;
        while (t < fadeTime)
        {
            t += Time.unscaledDeltaTime;
            tutorialText.alpha = Mathf.Lerp(start, target, t / fadeTime);
            yield return null;
        }
        tutorialText.alpha = target;
    }
}