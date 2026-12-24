using System;
using TMPro;
using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// Minimal world-space UI built from quads + TextMeshPro + box colliders. No canvas needed; stays sharp at any
    /// distance in a headset and on a TV, and works with saber rays, the mouse, or a hand held over a button.
    /// </summary>
    public static class UIKit
    {
        static Material panelMat, buttonMat, textMat, wordMat;
        static TMP_FontAsset font;
        static Font fontSource;

        public static Material PanelMat => panelMat ? panelMat : (panelMat = Assets.MakeTransparent("BS_Panel", Color.white, null, 2990));
        public static Material ButtonMat => buttonMat ? buttonMat : (buttonMat = Assets.MakeTransparent("BS_Button", Color.white, null, 2995));

        /// <summary>Use a company's own font (null = the default). Existing texts under 'live' are switched too.</summary>
        public static void SetFont(Font f, Transform live = null)
        {
            if (font && textMat && f == fontSource) return; // same font: every text keeps its material
            fontSource = f;
            var oldMat = textMat;
            var oldWord = wordMat;
            font = f ? TMP_FontAsset.CreateFontAsset(f) : TMP_Settings.defaultFontAsset;
            if (f && font != null && TMP_Settings.defaultFontAsset != null)
                font.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset> { TMP_Settings.defaultFontAsset };
            if (font == null) font = TMP_Settings.defaultFontAsset;
            // Own copy of the material: drawn after panels and buttons.
            textMat = new Material(font.material) { name = "BS_Text", renderQueue = 3100 };
            // Words that pop up during play: fat, with a dark outline and shadow, so they read on top of any effect.
            wordMat = new Material(textMat) { name = "BS_Word", renderQueue = 3150 };
            wordMat.EnableKeyword("OUTLINE_ON");
            wordMat.EnableKeyword("UNDERLAY_ON");
            wordMat.SetColor("_FaceColor", new Color(1.4f, 1.4f, 1.4f, 1f)); // brighter than white: glows on a TV
            wordMat.SetFloat("_FaceDilate", 0.22f);
            wordMat.SetColor("_OutlineColor", new Color(0.02f, 0.01f, 0.05f, 1f));
            wordMat.SetFloat("_OutlineWidth", 0.32f);
            wordMat.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.75f));
            wordMat.SetFloat("_UnderlayOffsetX", 0.7f);
            wordMat.SetFloat("_UnderlayOffsetY", -0.7f);
            wordMat.SetFloat("_UnderlayDilate", 0.4f);
            wordMat.SetFloat("_UnderlaySoftness", 0.35f);
            // The old materials go only after every text has let go of them (a text without one draws magenta).
            foreach (var t in live ? live.GetComponentsInChildren<TextMeshPro>(true) : UnityEngine.Object.FindObjectsByType<TextMeshPro>(FindObjectsInactive.Include))
            {
                var mat = oldWord && t.fontSharedMaterial == oldWord ? wordMat : textMat;
                t.font = font;
                t.fontSharedMaterial = mat;
            }
            if (oldMat) UnityEngine.Object.Destroy(oldMat);
            if (oldWord) UnityEngine.Object.Destroy(oldWord);
        }

        public static TextMeshPro Text(Transform parent, string text, float height, Color color, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            if (!font || !textMat) SetFont(null);
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            var tm = go.AddComponent<TextMeshPro>();
            tm.font = font;
            tm.fontSharedMaterial = textMat;
            tm.textWrappingMode = TextWrappingModes.NoWrap;
            tm.overflowMode = TextOverflowModes.Overflow;
            tm.richText = true;
            tm.raycastTarget = false;
            var rt = tm.rectTransform;
            float px = anchor == TextAnchor.MiddleLeft || anchor == TextAnchor.UpperLeft || anchor == TextAnchor.LowerLeft ? 0f
                     : anchor == TextAnchor.MiddleRight || anchor == TextAnchor.UpperRight || anchor == TextAnchor.LowerRight ? 1f : 0.5f;
            float py = anchor == TextAnchor.UpperLeft || anchor == TextAnchor.UpperCenter || anchor == TextAnchor.UpperRight ? 1f
                     : anchor == TextAnchor.LowerLeft || anchor == TextAnchor.LowerCenter || anchor == TextAnchor.LowerRight ? 0f : 0.5f;
            rt.pivot = new Vector2(px, py);
            rt.sizeDelta = new Vector2(4f, height);
            rt.localPosition = Vector3.zero;
            tm.horizontalAlignment = px == 0f ? HorizontalAlignmentOptions.Left : px == 1f ? HorizontalAlignmentOptions.Right : HorizontalAlignmentOptions.Center;
            tm.verticalAlignment = py == 1f ? VerticalAlignmentOptions.Top : py == 0f ? VerticalAlignmentOptions.Bottom : VerticalAlignmentOptions.Middle;
            tm.color = color;
            tm.text = text;
            SetHeight(tm, height);
            var mr = go.GetComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return tm;
        }

        /// <summary>A word that pops up during play (hits, misses, combos).</summary>
        public static TextMeshPro Word(Transform parent, float height)
        {
            var tm = Text(parent, "", height, Color.white, TextAnchor.MiddleCenter);
            tm.fontStyle = FontStyles.Bold | FontStyles.Italic;
            tm.fontSharedMaterial = wordMat;
            return tm;
        }

        /// <summary>World height of one line of text (TextMeshPro: 10 points = 1 unit).</summary>
        public static void SetHeight(TextMeshPro tm, float height) { tm.fontSize = height * 9f; }

        /// <summary>Shrink a text until it fits a width (long company names, song titles).</summary>
        public static TextMeshPro Fit(TextMeshPro tm, float maxWidth)
        {
            float w = tm.GetPreferredValues(tm.text, 100f, 10f).x;
            if (w > maxWidth) tm.fontSize *= maxWidth / w;
            return tm;
        }

        /// <summary>Wrap a paragraph to a width.</summary>
        public static TextMeshPro Wrap(TextMeshPro tm, float width)
        {
            tm.textWrappingMode = TextWrappingModes.Normal;
            tm.rectTransform.sizeDelta = new Vector2(width, tm.rectTransform.sizeDelta.y);
            return tm;
        }

        public static Transform Panel(Transform parent, Vector2 size, Color color, string name = "Panel")
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = SharedQuad;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = PanelMat;
            BrandColor.Apply(r, color);
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            // Panels block pointer rays so clicks can't reach screens behind them.
            var blocker = go.AddComponent<BoxCollider>();
            blocker.size = new Vector3(1f, 1f, 0.01f);
            // Children shouldn't inherit the panel scale: return a sibling-space container.
            var content = new GameObject(name + "_Content").transform;
            content.SetParent(parent, false);
            content.localPosition = go.transform.localPosition + new Vector3(0, 0, -0.005f);
            go.transform.SetParent(content, true);
            go.transform.localPosition = new Vector3(0, 0, 0.005f);
            return content;
        }

        static Mesh quad;
        public static Mesh SharedQuad => quad ? quad : (quad = MeshFactory.Quad(1f, 1f));

        public static UIButton Button(Transform parent, string label, Vector2 size, Vector3 localPos, Action onClick, Color? color = null, float textHeight = 0f)
        {
            var go = new GameObject("Button_" + label);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;

            var bg = new GameObject("Bg");
            bg.transform.SetParent(go.transform, false);
            bg.transform.localScale = new Vector3(size.x, size.y, 1f);
            bg.AddComponent<MeshFilter>().sharedMesh = SharedQuad;
            var r = bg.AddComponent<MeshRenderer>();
            r.sharedMaterial = ButtonMat;

            var col = go.AddComponent<BoxCollider>();
            col.size = new Vector3(size.x, size.y, 0.04f);

            var b = go.AddComponent<UIButton>();
            b.Background = r;
            b.BaseColor = color ?? new Color(0.18f, 0.22f, 0.32f, 0.95f);
            b.OnClick = onClick;
            b.Label = Text(go.transform, label, textHeight > 0 ? textHeight : Mathf.Min(size.y * 0.45f, 0.07f), Color.white);
            b.Label.transform.localPosition = new Vector3(0, 0, -0.006f);
            Fit(b.Label, size.x * 0.92f);
            b.Size = size;
            b.Refresh();
            return b;
        }

        static int lastClickFrame = -1;

        /// <summary>
        /// One UI action per frame: a single trigger pull can't press a button AND count as "continue", and two
        /// lasers on two buttons can't fire both. Returns false if something already acted this frame.
        /// </summary>
        public static bool ConsumeClick()
        {
            if (Time.frameCount == lastClickFrame) return false;
            lastClickFrame = Time.frameCount;
            return true;
        }

        public static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(t.GetChild(i).gameObject);
        }

        /// <summary>Place a UI root in front of the player at a comfortable distance, facing them.</summary>
        public static void PlaceInFront(Transform t, float distance, float heightOffset)
        {
            var cam = Game.Rig.Cam.transform;
            Vector3 fwd = Game.Rig.IsXR ? Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized : Vector3.forward;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            Vector3 basePos = Game.Rig.IsXR ? cam.position : new Vector3(0, Cfg.ChestY + 0.45f, 0);
            t.position = new Vector3(basePos.x, Cfg.ChestY + heightOffset, basePos.z) + fwd * distance;
            t.rotation = Quaternion.LookRotation(fwd, Vector3.up);
            if (Game.Mode == BoothMode.Motion) t.localScale = Vector3.one * 1.35f; // read from 2-3 m in front of a TV
        }
    }

    public class UIButton : MonoBehaviour
    {
        public Renderer Background;
        public TextMeshPro Label;
        [NonSerialized] public Vector2 Size;
        /// <summary>Seconds the button must be held before it acts (0 = a normal click). For things that can't be undone.</summary>
        [NonSerialized] public float HoldSeconds;
        public Color BaseColor;
        public Action OnClick;
        public bool Interactable = true;
        public bool Selected;
        bool hovered;
        float press;

        public void SetHover(bool h) { if (h != hovered) { hovered = h; Refresh(); } }

        public void Click()
        {
            if (!Interactable || !UIKit.ConsumeClick()) return;
            if (HoldSeconds > 0f && held < HoldSeconds) { holding = true; return; }
            Fire();
        }

        void Fire()
        {
            press = 1f;
            Game.Sfx?.UIClick();
            OnClick?.Invoke();
        }

        public void SetLabel(string s) { if (Label) Label.text = s; }

        public void Refresh()
        {
            if (!Background) return;
            Color c = BaseColor;
            if (Selected) c = Color.Lerp(c, Color.white, 0.35f);
            if (hovered && Interactable) c = Color.Lerp(c, Color.white, 0.25f);
            if (!Interactable) c = new Color(c.r * 0.5f, c.g * 0.5f, c.b * 0.5f, c.a * 0.6f);
            BrandColor.Apply(Background, c);
            if (Label) Label.color = Interactable ? Color.white : new Color(1, 1, 1, 0.4f);
        }

        bool holding;
        float held;
        Transform fill;

        /// <summary>0..1 fill across the button: hold-to-confirm, or a hand hovering over it in Motion mode.</summary>
        public void SetFill(float k)
        {
            if (k <= 0f) { if (fill) fill.gameObject.SetActive(false); return; }
            if (!fill)
            {
                fill = new GameObject("Fill").transform;
                fill.SetParent(transform, false);
                fill.gameObject.AddComponent<MeshFilter>().sharedMesh = UIKit.SharedQuad;
                var r = fill.gameObject.AddComponent<MeshRenderer>();
                r.sharedMaterial = UIKit.ButtonMat;
                BrandColor.Apply(r, new Color(1f, 1f, 1f, 0.35f));
            }
            fill.gameObject.SetActive(true);
            k = Mathf.Clamp01(k);
            fill.localScale = new Vector3(Size.x * k, Size.y, 1f);
            fill.localPosition = new Vector3(-Size.x * (1f - k) * 0.5f, 0f, -0.003f);
        }

        void Update()
        {
            if (holding)
            {
                bool down = hovered && (XRInputs.Trigger(0) || XRInputs.Trigger(1) || DesktopInput.MouseHeld(0));
                held = down ? held + Time.unscaledDeltaTime : 0f;
                SetFill(held / HoldSeconds);
                if (!down) holding = false;
                else if (held >= HoldSeconds) { holding = false; held = 0f; SetFill(0f); Fire(); }
            }
            if (press > 0f)
            {
                press = Mathf.MoveTowards(press, 0f, Time.deltaTime * 6f);
                transform.localScale = Vector3.one * (1f - 0.06f * press);
            }
        }
    }
}
