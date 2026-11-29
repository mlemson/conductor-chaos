using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace ConductorChaos
{
    internal static class GameLanguage
    {
        internal enum Language { Dutch = 1, English = 2 }

        private const string Preference = "ChaosUI.Language";
        private static Language selection;
        private static Dictionary<string, string> english;

        internal static event Action Changed;
        internal static bool HasSelection => selection != 0;
        internal static Language Current => selection == Language.English ? Language.English : Language.Dutch;
        internal static CultureInfo Culture => CultureInfo.GetCultureInfo(Current == Language.English ? "en-GB" : "nl-NL");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void LoadPreference()
        {
            var saved = (Language)PlayerPrefs.GetInt(Preference);
            selection = saved is Language.Dutch or Language.English ? saved : 0;
            Changed = null;
            english = null;
        }

        internal static void Choose(Language language)
        {
            if (selection == language) return;
            selection = language;
            try
            {
                PlayerPrefs.SetInt(Preference, (int)language);
                PlayerPrefs.Save();
            }
            catch (PlayerPrefsException error)
            {
                Debug.LogWarning($"Could not save the game language: {error.Message}");
            }
            Changed?.Invoke();
        }

        internal static string Text(string source)
        {
            if (Current != Language.English || string.IsNullOrEmpty(source)) return source;
            return English.TryGetValue(source, out string translated) ? translated : source;
        }

        internal static string Format(FormattableString source) =>
            string.Format(Culture, Text(source.Format), source.GetArguments());

        internal static void SetCaption(Text label, string source)
        {
            label.text = Text(source);
            if (string.IsNullOrEmpty(source) || !English.ContainsKey(source)) return;
            if (!label.TryGetComponent<LocalizedCaption>(out var caption))
                caption = label.gameObject.AddComponent<LocalizedCaption>();
            caption.Set(label, source);
        }

        private static Dictionary<string, string> English
        {
            get
            {
                if (english != null) return english;
                var catalog = Resources.Load<TextAsset>("English");
                if (!catalog) Debug.LogError("The English localization catalog is missing.");
                return english = ReadCatalog(catalog ? catalog.text : "");
            }
        }

        private static Dictionary<string, string> ReadCatalog(string text)
        {
            var entries = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string row in text.Split('\n'))
            {
                if (string.IsNullOrWhiteSpace(row) || row[0] == '#') continue;
                int separator = row.IndexOf('\t');
                if (separator <= 0) continue;
                string source = row.Substring(0, separator).Replace("\\n", "\n");
                entries.Add(source, row.Substring(separator + 1).TrimEnd('\r').Replace("\\n", "\n").Replace("\\s", " "));
            }
            return entries;
        }
    }

    // Keeps labels created once in the current language. Presenters can still overwrite their text.
    internal sealed class LocalizedCaption : MonoBehaviour
    {
        private Text label;
        private string source, previous;

        internal void Set(Text target, string caption)
        {
            label = target;
            source = caption;
            previous = target.text;
        }

        private void OnEnable()
        {
            GameLanguage.Changed += Refresh;
            Refresh();
        }

        private void OnDisable() => GameLanguage.Changed -= Refresh;

        private void Refresh()
        {
            if (label && label.text == previous)
                label.text = previous = GameLanguage.Text(source);
        }
    }
}
