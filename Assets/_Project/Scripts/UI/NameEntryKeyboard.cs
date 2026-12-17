using System;
using System.Collections.Generic;
using System.Text;
using BasketArcade.Ranking;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace BasketArcade.UI
{
    /// <summary>
    /// The VR keyboard for the leaderboard name: point a laser and pull the trigger (a PC keyboard types too).
    /// English letters and numbers, or かな (hiragana / katakana, with ゛ ゜ and small kana) for Japanese names; up to
    /// 12 characters. Offers the last name used. OK saves it; SKIP (or an empty name) saves as Anonymous / 名無しプレイヤー.
    /// The lasers are switched on only while it is open, so they never get in the way of grabbing balls.
    /// </summary>
    public sealed class NameEntryKeyboard : MonoBehaviour
    {
        public const float Distance = 1.05f;
        const float Width = 1240f, Height = 860f, Scale = 0.00085f;

        [Tooltip("Laser pointers (switched on while typing).")]
        [SerializeField] GameObject[] m_Rays = new GameObject[0];
        [SerializeField] AudioClip m_Click;

        static readonly string[] k_Latin = { "1234567890", "QWERTYUIOP", "ASDFGHJKL-", "ZXCVBNM._!" };
        static readonly string[] k_Kana = { "あいうえおかきくけこ", "さしすせそたちつてと", "なにぬねのはひふへほ", "まみむめもやゆよらり", "るれろわをんーゃゅょ" };

        public static bool IsOpen { get; private set; }
        public static NameEntryKeyboard Instance { get; private set; }

        public string Text { get; private set; } = "";
        public bool KanaMode { get; private set; }
        public bool Katakana { get; private set; }

        Canvas m_Canvas;
        TextMeshProUGUI m_Title, m_Field, m_Hint;
        readonly List<(Button button, TextMeshProUGUI label, int row, int column)> m_Keys = new List<(Button, TextMeshProUGUI, int, int)>();
        TextMeshProUGUI m_ModeLabel, m_KanaTypeLabel, m_OkLabel, m_SkipLabel, m_DelLabel, m_SpaceLabel;
        GameObject m_KanaExtras;
        Action<string> m_OnDone;
        AudioSource m_Audio;
        float m_OpenedAt;

        void Awake()
        {
            Instance = this;
            Build();
            Close(false);
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
            if (Keyboard.current != null)
                Keyboard.current.onTextInput -= OnTextInput;
            IsOpen = false;
        }

        // ---------- Text editing (public for tests) ----------

        public void Type(string s)
        {
            if (string.IsNullOrEmpty(s))
                return;
            foreach (var c in s)
            {
                if (Text.Length >= Leaderboards.MaxNameLength)
                    break;
                if (char.IsControl(c))
                    continue;
                Text += KanaMode && Katakana ? ToKatakana(c) : c;
            }
            Refresh();
        }

        public void Backspace()
        {
            if (Text.Length > 0)
                Text = Text.Substring(0, Text.Length - 1);
            Refresh();
        }

        public void SetText(string text)
        {
            Text = Leaderboards.CleanName(text);
            Refresh();
        }

        /// <summary>゛ on the last character (か→が, う→ゔ); pressing it again takes it off.</summary>
        public void Dakuten() => ReplaceLast(c => ShiftMark(c, 1));
        /// <summary>゜ on the last character (は→ぱ).</summary>
        public void Handakuten() => ReplaceLast(c => ShiftMark(c, 2));
        /// <summary>Small kana for the last character (つ→っ, や→ゃ), and back.</summary>
        public void Small() => ReplaceLast(ToggleSmall);

        void ReplaceLast(Func<char, char> change)
        {
            if (Text.Length == 0)
                return;
            Text = Text.Substring(0, Text.Length - 1) + change(Text[Text.Length - 1]);
            Refresh();
        }

        const string k_Voiced = "かきくけこさしすせそたちつてとはひふへほ";
        const string k_SmallFrom = "あいうえおつやゆよわ";
        const string k_SmallTo = "ぁぃぅぇぉっゃゅょゎ";

        public static char ToKatakana(char c) => c >= 'ぁ' && c <= 'ゖ' ? (char)(c + 0x60) : c;
        static char ToHiragana(char c) => c >= 'ァ' && c <= 'ヶ' ? (char)(c - 0x60) : c;

        public static char ShiftMark(char c, int mark)
        {
            var katakana = c >= 'ァ' && c <= 'ヶ';
            var h = ToHiragana(c);
            char result = h;
            if (mark == 1)
            {
                if (k_Voiced.IndexOf(h) >= 0) result = (char)(h + 1);
                else if (h > 0 && k_Voiced.IndexOf((char)(h - 1)) >= 0 && "がぎぐげござじずぜぞだぢづでどばびぶべぼ".IndexOf(h) >= 0) result = (char)(h - 1);
                else if (h == 'う') result = 'ゔ';
                else if (h == 'ゔ') result = 'う';
                else if ("ぱぴぷぺぽ".IndexOf(h) >= 0) result = (char)(h - 1);
            }
            else
            {
                if ("はひふへほ".IndexOf(h) >= 0) result = (char)(h + 2);
                else if ("ぱぴぷぺぽ".IndexOf(h) >= 0) result = (char)(h - 2);
                else if ("ばびぶべぼ".IndexOf(h) >= 0) result = (char)(h + 1);
            }
            return katakana ? ToKatakana(result) : result;
        }

        static char ToggleSmall(char c)
        {
            var katakana = c >= 'ァ' && c <= 'ヶ';
            var h = ToHiragana(c);
            var i = k_SmallFrom.IndexOf(h);
            var j = k_SmallTo.IndexOf(h);
            var result = i >= 0 ? k_SmallTo[i] : j >= 0 ? k_SmallFrom[j] : h;
            return katakana ? ToKatakana(result) : result;
        }

        public void SetKana(bool kana)
        {
            KanaMode = kana;
            Relabel();
        }

        public void ToggleKatakana()
        {
            Katakana = !Katakana;
            Relabel();
        }

        // ---------- Open / close ----------

        /// <summary>Opens in front of <paramref name="view"/> (the main camera when null) with the last name used.</summary>
        public void Open(Action<string> onDone, Transform view = null)
        {
            Build();
            m_OnDone = onDone;
            Text = Leaderboards.CleanName(Leaderboards.LastName);
            KanaMode = Loc.IsJapanese && ContainsKana(Text);
            Katakana = false;
            m_Canvas.gameObject.SetActive(true);
            IsOpen = true;
            m_OpenedAt = Time.unscaledTime;
            foreach (var ray in m_Rays)
                if (ray != null) ray.SetActive(true);
            if (Keyboard.current != null)
            {
                Keyboard.current.onTextInput -= OnTextInput;
                Keyboard.current.onTextInput += OnTextInput;
            }
            Place(view);
            Relabel();
        }

        /// <summary>OK: saves the name typed (empty = Anonymous).</summary>
        public void Submit() => Finish(Text);

        /// <summary>SKIP: saves as Anonymous / 名無しプレイヤー.</summary>
        public void Skip() => Finish("");

        void Finish(string name)
        {
            if (!IsOpen)
                return;
            var done = m_OnDone;
            Close(true);
            done?.Invoke(Leaderboards.CleanName(name));
        }

        void Close(bool click)
        {
            if (click)
                Click();
            m_OnDone = null;
            IsOpen = false;
            if (m_Canvas != null)
                m_Canvas.gameObject.SetActive(false);
            foreach (var ray in m_Rays)
                if (ray != null) ray.SetActive(false);
            if (Keyboard.current != null)
                Keyboard.current.onTextInput -= OnTextInput;
        }

        static bool ContainsKana(string s)
        {
            foreach (var c in s)
                if (c >= '぀' && c <= 'ヿ') return true;
            return false;
        }

        void OnTextInput(char c)
        {
            // Ignore the key that confirmed the results (Enter) and keys pressed in the same moment the keyboard opened.
            if (!IsOpen || Time.unscaledTime - m_OpenedAt < 0.2f || char.IsControl(c))
                return;
            Type(c.ToString());
        }

        void Update()
        {
            if (!IsOpen || Keyboard.current == null || Time.unscaledTime - m_OpenedAt < 0.2f)
                return;
            if (Keyboard.current.backspaceKey.wasPressedThisFrame)
                Backspace();
            else if (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.numpadEnterKey.wasPressedThisFrame)
                Submit();
            else if (Keyboard.current.escapeKey.wasPressedThisFrame)
                Skip();
        }

        public void Place(Transform view)
        {
            if (view == null)
                view = Camera.main != null ? Camera.main.transform : null;
            if (view == null || m_Canvas == null)
                return;
            var forward = Vector3.ProjectOnPlane(view.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f)
                forward = Vector3.forward;
            forward.Normalize();
            var t = m_Canvas.transform;
            t.position = view.position + forward * Distance + Vector3.down * 0.5f;
            // Tilted up towards you like a desk keyboard.
            t.rotation = Quaternion.LookRotation(forward, Vector3.up) * Quaternion.Euler(35f, 0f, 0f);
            if (m_Canvas.worldCamera == null && Camera.main != null)
                m_Canvas.worldCamera = Camera.main;
        }

        void Click()
        {
            if (m_Audio != null && m_Click != null)
                m_Audio.PlayOneShot(m_Click, 0.7f);
        }

        // ---------- Visuals ----------

        void Refresh()
        {
            if (m_Field == null)
                return;
            m_Field.text = Text.Length > 0
                ? $"{Text}<color=#FFD54A>_</color>"
                : $"<color=#7F8FA0>{Loc.Get("lb.anonymous")}</color>";
        }

        void Relabel()
        {
            if (m_Canvas == null)
                return;
            m_Title.text = Loc.Get("kb.title");
            m_Hint.text = Loc.Get("kb.hint");
            var rows = KanaMode ? k_Kana : k_Latin;
            foreach (var (button, label, row, column) in m_Keys)
            {
                var line = row < rows.Length ? rows[row] : "";
                var visible = column < line.Length;
                button.gameObject.SetActive(visible);
                if (visible)
                    label.text = (KanaMode && Katakana ? ToKatakana(line[column]) : line[column]).ToString();
            }
            m_KanaExtras.SetActive(KanaMode);
            m_ModeLabel.text = KanaMode ? Loc.Get("kb.abc") : Loc.Get("kb.kana");
            m_KanaTypeLabel.text = Katakana ? Loc.Get("kb.hiragana") : Loc.Get("kb.katakana");
            m_OkLabel.text = Loc.Get("kb.ok");
            m_SkipLabel.text = Loc.Get("kb.skip");
            m_DelLabel.text = Loc.Get("kb.del");
            m_SpaceLabel.text = Loc.Get("kb.space");
            // Every key may show kana, and the name may be kana: always the Japanese-capable font when there is one.
            var all = m_Canvas.GetComponentsInChildren<TMP_Text>(true);
            JapaneseFont.Apply(m_Canvas.gameObject, all);
            Refresh();
        }

        public void Build()
        {
            if (m_Canvas != null)
                return;
            var go = new GameObject("Name Entry Canvas", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            m_Canvas = go.AddComponent<Canvas>();
            m_Canvas.renderMode = RenderMode.WorldSpace;
            m_Canvas.sortingOrder = 60;
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;
            go.AddComponent<GraphicRaycaster>();
            go.AddComponent<TrackedDeviceGraphicRaycaster>();
            var rect = (RectTransform)go.transform;
            rect.sizeDelta = new Vector2(Width, Height);
            rect.localScale = Vector3.one * Scale;
            m_Audio = go.AddComponent<AudioSource>();
            m_Audio.playOnAwake = false;
            m_Audio.spatialBlend = 0f;

            Panel("Border", rect, Vector2.zero, new Vector2(Width + 14f, Height + 14f), new Color(1f, 0.55f, 0.1f, 0.95f));
            Panel("Background", rect, Vector2.zero, new Vector2(Width, Height), new Color(0.05f, 0.07f, 0.12f, 0.96f));
            m_Title = Label("Title", rect, new Vector2(0f, Height / 2f - 50f), new Vector2(Width - 60f, 70f), 52f);
            m_Title.fontStyle = FontStyles.Bold | FontStyles.Italic;
            Panel("Field Background", rect, new Vector2(0f, Height / 2f - 135f), new Vector2(760f, 84f), new Color(0.12f, 0.15f, 0.22f));
            m_Field = Label("Name Field", rect, new Vector2(0f, Height / 2f - 135f), new Vector2(740f, 80f), 54f);
            m_Hint = Label("Hint", rect, new Vector2(0f, -Height / 2f + 28f), new Vector2(Width - 60f, 40f), 26f);
            m_Hint.color = new Color(0.7f, 0.78f, 0.88f);

            const float key = 104f, gap = 10f;
            var top = Height / 2f - 240f;
            for (var row = 0; row < 5; row++)
            {
                for (var column = 0; column < 10; column++)
                {
                    var x = (column - 4.5f) * (key + gap);
                    var y = top - row * (key * 0.86f + gap);
                    var (button, label) = Key($"Key {row}-{column}", rect, new Vector2(x, y), new Vector2(key, key * 0.86f), new Color(0.2f, 0.25f, 0.36f), 44f);
                    m_Keys.Add((button, label, row, column));
                    button.onClick.AddListener(() => { Click(); Type(label.text); });
                }
            }

            // Bottom row: mode, space, delete, OK, SKIP.
            var bottom = top - 5 * (key * 0.86f + gap) - 10f;
            var (mode, modeLabel) = Key("Mode Key", rect, new Vector2(-455f, bottom), new Vector2(190f, 84f), new Color(0.35f, 0.3f, 0.6f), 34f);
            mode.onClick.AddListener(() => { Click(); SetKana(!KanaMode); });
            m_ModeLabel = modeLabel;
            var (space, spaceLabel) = Key("Space Key", rect, new Vector2(-230f, bottom), new Vector2(240f, 84f), new Color(0.2f, 0.25f, 0.36f), 34f);
            space.onClick.AddListener(() => { Click(); Type(" "); });
            m_SpaceLabel = spaceLabel;
            var (del, delLabel) = Key("Delete Key", rect, new Vector2(-15f, bottom), new Vector2(190f, 84f), new Color(0.55f, 0.25f, 0.25f), 34f);
            del.onClick.AddListener(() => { Click(); Backspace(); });
            m_DelLabel = delLabel;
            var (ok, okLabel) = Key("OK Key", rect, new Vector2(210f, bottom), new Vector2(240f, 84f), new Color(1f, 0.55f, 0.1f), 40f);
            ok.onClick.AddListener(Submit);
            m_OkLabel = okLabel;
            var (skip, skipLabel) = Key("Skip Key", rect, new Vector2(435f, bottom), new Vector2(190f, 84f), new Color(0.3f, 0.33f, 0.4f), 34f);
            skip.onClick.AddListener(Skip);
            m_SkipLabel = skipLabel;

            // Kana extras beside the name field: ゛ ゜ small, and hiragana / katakana.
            m_KanaExtras = new GameObject("Kana Extras", typeof(RectTransform));
            m_KanaExtras.transform.SetParent(rect, false);
            var extras = (RectTransform)m_KanaExtras.transform;
            var (dakuten, dl) = Key("Dakuten Key", extras, new Vector2(-560f, Height / 2f - 135f), new Vector2(84f, 80f), new Color(0.35f, 0.3f, 0.6f), 44f);
            dl.text = "゛";
            dakuten.onClick.AddListener(() => { Click(); Dakuten(); });
            var (handakuten, hl) = Key("Handakuten Key", extras, new Vector2(-466f, Height / 2f - 135f), new Vector2(84f, 80f), new Color(0.35f, 0.3f, 0.6f), 44f);
            hl.text = "゜";
            handakuten.onClick.AddListener(() => { Click(); Handakuten(); });
            var (small, sl) = Key("Small Key", extras, new Vector2(466f, Height / 2f - 135f), new Vector2(84f, 80f), new Color(0.35f, 0.3f, 0.6f), 36f);
            sl.text = "小";
            small.onClick.AddListener(() => { Click(); Small(); });
            var (kanaType, kl) = Key("Katakana Key", extras, new Vector2(540f, Height / 2f - 50f), new Vector2(200f, 64f), new Color(0.35f, 0.3f, 0.6f), 28f);
            kanaType.onClick.AddListener(() => { Click(); ToggleKatakana(); });
            m_KanaTypeLabel = kl;
        }

        static Image Panel(string name, Transform parent, Vector2 position, Vector2 size, Color colour)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var image = go.GetComponent<Image>();
            image.color = colour;
            image.raycastTarget = false;
            return image;
        }

        static TextMeshProUGUI Label(string name, Transform parent, Vector2 position, Vector2 size, float fontSize)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var text = go.AddComponent<TextMeshProUGUI>();
            text.fontSize = fontSize;
            text.enableAutoSizing = true;
            text.fontSizeMin = 14f;
            text.fontSizeMax = fontSize;
            text.alignment = TextAlignmentOptions.Center;
            text.color = Color.white;
            text.raycastTarget = false;
            if (TMP_Settings.defaultFontAsset != null)
                text.font = TMP_Settings.defaultFontAsset;
            return text;
        }

        static (Button, TextMeshProUGUI) Key(string name, Transform parent, Vector2 position, Vector2 size, Color colour, float fontSize)
        {
            var image = Panel(name, parent, position, size, Color.white);
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colours = button.colors;
            colours.normalColor = colour;
            colours.highlightedColor = Color.Lerp(colour, Color.white, 0.4f);
            colours.pressedColor = Color.Lerp(colour, new Color(1f, 0.8f, 0.2f), 0.6f);
            colours.selectedColor = colour;
            colours.fadeDuration = 0.05f;
            button.colors = colours;
            var label = Label("Label", image.transform, Vector2.zero, size - new Vector2(10f, 8f), fontSize);
            label.fontStyle = FontStyles.Bold;
            return (button, label);
        }
    }
}
