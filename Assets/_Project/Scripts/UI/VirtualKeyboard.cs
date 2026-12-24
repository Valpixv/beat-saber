using System;
using UnityEngine;

namespace BoothSaber
{
    /// <summary>Big floating keyboard (laser/mouse). Physical keyboard typing also works on desktop.</summary>
    public class VirtualKeyboard : MonoBehaviour
    {
        public Action<char> OnChar;
        public Action<string> OnText;
        public Action OnBackspace;
        public Action OnDone;

        static readonly string[] NameRows = { "1234567890", "QWERTYUIOP", "ASDFGHJKL-", "ZXCVBNM_." };
        static readonly string[] EmailRows = { "1234567890", "QWERTYUIOP", "ASDFGHJKL-", "ZXCVBNM_.@" };

        public UIButton DoneButton { get; private set; }

        public static VirtualKeyboard Build(Transform parent, Vector3 localPos, bool emailKeys, Action<char> onChar, Action onBack, Action onDone, string doneLabel = "DONE", Action<string> onText = null)
        {
            var root = new GameObject("Keyboard");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPos;
            var kb = root.AddComponent<VirtualKeyboard>();
            kb.OnChar = onChar; kb.OnBackspace = onBack; kb.OnDone = onDone; kb.OnText = onText;

            const float key = 0.105f, gap = 0.012f;
            var rows = emailKeys ? EmailRows : NameRows;
            for (int r = 0; r < rows.Length; r++)
            {
                string row = rows[r];
                float width = row.Length * (key + gap) - gap; // computed from the real key count (centred)
                for (int i = 0; i < row.Length; i++)
                {
                    char c = row[i];
                    var pos = new Vector3(-width / 2 + key / 2 + i * (key + gap), -r * (key + gap), 0);
                    UIKit.Button(root.transform, c.ToString(), new Vector2(key, key), pos, () => kb.OnChar?.Invoke(c));
                }
            }
            float y = -rows.Length * (key + gap);
            if (emailKeys)
            {
                UIKit.Button(root.transform, "@gmail.com", new Vector2(0.3f, key), new Vector3(-0.44f, y, 0), () => kb.OnText?.Invoke("@gmail.com"), null, 0.04f);
                UIKit.Button(root.transform, ".com", new Vector2(0.17f, key), new Vector3(-0.19f, y, 0), () => kb.OnText?.Invoke(".com"), null, 0.04f);
                UIKit.Button(root.transform, "DEL", new Vector2(0.2f, key), new Vector3(0.02f, y, 0), () => kb.OnBackspace?.Invoke(), new Color(0.45f, 0.2f, 0.2f, 0.95f));
                kb.DoneButton = UIKit.Button(root.transform, doneLabel, new Vector2(0.3f, key), new Vector3(0.3f, y, 0), () => kb.OnDone?.Invoke(), new Color(0.15f, 0.5f, 0.25f, 0.95f));
            }
            else
            {
                UIKit.Button(root.transform, "SPACE", new Vector2(0.45f, key), new Vector3(-0.28f, y, 0), () => kb.OnChar?.Invoke(' '));
                UIKit.Button(root.transform, "DEL", new Vector2(0.22f, key), new Vector3(0.1f, y, 0), () => kb.OnBackspace?.Invoke(), new Color(0.45f, 0.2f, 0.2f, 0.95f));
                kb.DoneButton = UIKit.Button(root.transform, doneLabel, new Vector2(0.3f, key), new Vector3(0.42f, y, 0), () => kb.OnDone?.Invoke(), new Color(0.15f, 0.5f, 0.25f, 0.95f));
            }
            return kb;
        }

        void Update()
        {
            if (Game.Flow != null && Game.Flow.OperatorOpen) return;
            if (Game.Rig.IsXR && Game.SaberControl.Mode == SaberDriveMode.XR) return;
            foreach (var c in DesktopInput.TypedThisFrame) OnChar?.Invoke(char.ToUpperInvariant(c));
            if (DesktopInput.KeyDown(DKey.Backspace)) OnBackspace?.Invoke();
            if (DesktopInput.KeyDown(DKey.Enter)) OnDone?.Invoke();
        }
    }
}
