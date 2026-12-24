using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// Menu pointing: in VR each saber is a laser pointer (trigger = click); on desktop the mouse is; in Motion mode a
    /// raised hand is a cursor and holding it over a button for a second presses it (the operator can still use the mouse).
    /// Disabled during play so swings never press buttons.
    /// </summary>
    public class UIPointer : MonoBehaviour
    {
        public bool PointerEnabled = true;
        readonly UIButton[] hovered = new UIButton[3];
        readonly LineRenderer[] lasers = new LineRenderer[2];
        readonly Transform[] dots = new Transform[2];

        void Awake()
        {
            for (int h = 0; h < 2; h++)
            {
                var go = new GameObject("Laser" + h);
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.positionCount = 2;
                lr.widthMultiplier = 0.006f;
                lr.sharedMaterial = Assets.MakeAdditive("BS_Laser", Assets.White);
                lr.useWorldSpace = true;
                lr.enabled = false;
                lasers[h] = lr;

                var dot = new GameObject("Dot" + h);
                dot.transform.SetParent(transform, false);
                dot.AddComponent<MeshFilter>().sharedMesh = UIKit.SharedQuad;
                var dm = Assets.MakeAdditive("BS_PointerDot", Assets.SoftDot);
                dot.AddComponent<MeshRenderer>().sharedMaterial = dm;
                dot.transform.localScale = Vector3.one * 0.03f;
                dot.SetActive(false);
                dots[h] = dot.transform;
            }
        }

        void Update()
        {
            if (!PointerEnabled)
            {
                for (int i = 0; i < 3; i++) SetHovered(i, null);
                for (int h = 0; h < 2; h++) { lasers[h].enabled = false; dots[h].gameObject.SetActive(false); }
                return;
            }

            if (Game.Rig.IsXR && Game.SaberControl.Mode == SaberDriveMode.XR)
            {
                for (int h = 0; h < 2; h++)
                {
                    var s = Game.Sabers[h];
                    var ray = new Ray(s.transform.position, s.transform.forward);
                    var b = Cast(ray, out var hit);
                    next[h] = b;
                    var lr = lasers[h];
                    lr.enabled = true;
                    Vector3 end = b ? hit.point : ray.origin + ray.direction * 3f;
                    lr.SetPosition(0, ray.origin + ray.direction * Cfg.BladeLength);
                    lr.SetPosition(1, end);
                    var c = h == 0 ? Game.Brand.Active.leftColor : Game.Brand.Active.rightColor;
                    lr.startColor = new Color(c.r, c.g, c.b, 0.2f);
                    lr.endColor = new Color(c.r, c.g, c.b, b ? 0.9f : 0.05f);
                    dots[h].gameObject.SetActive(b);
                    if (b)
                    {
                        dots[h].position = hit.point - ray.direction * 0.01f;
                        dots[h].rotation = Quaternion.LookRotation(ray.direction);
                    }
                    if (b && XRInputs.TriggerDown(h))
                    {
                        XRInputs.Haptic(h, 0.3f, 0.02f);
                        b.Click();
                    }
                }
                next[2] = null;
                ApplyHover();
            }
            else
            {
                for (int h = 0; h < 2; h++) { lasers[h].enabled = false; dots[h].gameObject.SetActive(false); next[h] = null; }
                bool hands = Game.Mode == BoothMode.Motion && XRPlatformHooks.BodyTracker != null && Game.Flow != null && !Game.Flow.OperatorOpen;
                if (hands) HandCursors();
                var ray = Game.Rig.Cam.ScreenPointToRay(DesktopInput.MousePosition);
                var b = Cast(ray, out _);
                next[2] = b;
                ApplyHover();
                if (b && DesktopInput.MouseDown(0)) b.Click();
                else if (hands) Dwell();
            }
        }

        const float DwellSeconds = 1f;
        UIButton dwelling;
        float dwell;
        readonly Vector2[] cursor = new Vector2[2];

        void HandCursors()
        {
            var cam = Game.Rig.Cam;
            for (int h = 0; h < 2; h++)
            {
                if (!XRPlatformHooks.BodyTracker.TryCursor(h, out var v)) { cursor[h] = Vector2.zero; continue; }
                cursor[h] = cursor[h] == Vector2.zero ? v : Vector2.Lerp(cursor[h], v, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 14f));
                var ray = cam.ViewportPointToRay(cursor[h]);
                var b = Cast(ray, out var hit);
                next[h] = b;
                dots[h].gameObject.SetActive(true);
                dots[h].localScale = Vector3.one * 0.16f;
                dots[h].position = b ? hit.point - ray.direction * 0.02f : ray.GetPoint(2.4f);
                dots[h].rotation = Quaternion.LookRotation(ray.direction);
                BrandColor.Apply(dots[h].GetComponent<Renderer>(), Color.Lerp(h == 0 ? Game.Brand.Active.leftColor : Game.Brand.Active.rightColor, Color.white, 0.3f));
            }
        }

        /// <summary>Holding a hand over a button fills it; a full button is pressed once, then the hand has to leave it.</summary>
        void Dwell()
        {
            var want = dwelling && (next[0] == dwelling || next[1] == dwelling) ? dwelling : next[1] ? next[1] : next[0];
            if (want != dwelling)
            {
                if (dwelling) dwelling.SetFill(0f);
                dwelling = want;
                dwell = 0f;
            }
            if (!dwelling || !dwelling.Interactable || dwell < 0f) return;
            dwell += Time.unscaledDeltaTime;
            dwelling.SetFill(dwell / DwellSeconds);
            if (dwell < DwellSeconds) return;
            dwell = -1f;
            dwelling.SetFill(0f);
            dwelling.Click();
        }

        readonly UIButton[] next = new UIButton[3];

        /// <summary>Hover = union of all pointers (no flicker when both lasers aim at the same button).</summary>
        void ApplyHover()
        {
            for (int i = 0; i < 3; i++)
            {
                var old = hovered[i];
                if (old && old != next[0] && old != next[1] && old != next[2]) old.SetHover(false);
            }
            for (int i = 0; i < 3; i++)
            {
                hovered[i] = next[i];
                if (next[i]) next[i].SetHover(true);
            }
        }

        static UIButton Cast(Ray ray, out RaycastHit hit)
        {
            if (Physics.Raycast(ray, out hit, 10f, ~0, QueryTriggerInteraction.Collide))
                return hit.collider.GetComponent<UIButton>();
            return null;
        }

        void SetHovered(int i, UIButton b)
        {
            if (hovered[i] == b) return;
            if (hovered[i]) hovered[i].SetHover(false);
            hovered[i] = b;
            if (b) b.SetHover(true);
        }

        /// <summary>True if any pointer is over a button (so a global "trigger = continue" doesn't double-fire).</summary>
        public bool OverButton => hovered[0] || hovered[1] || hovered[2];
    }
}
