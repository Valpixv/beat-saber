using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// Motion mode: a small mirrored camera picture in the corner, so visitors see how to stand. Its frame is green when
    /// the player is tracked and amber when nobody is found. It hides while a run goes well.
    /// </summary>
    public class MotionPreview : MonoBehaviour
    {
        Renderer frame, picture;
        Transform root;
        float shown;

        void Start()
        {
            root = new GameObject("CameraPreview").transform;
            root.SetParent(Game.Rig.Cam.transform, false);
            frame = Quad("Frame", Color.white, null, 3950);
            picture = Quad("Picture", Color.white, null, 3951);
            picture.sharedMaterial.mainTextureScale = new Vector2(-1f, 1f); // a mirror, as people expect
            picture.sharedMaterial.mainTextureOffset = new Vector2(1f, 0f);
        }

        Renderer Quad(string name, Color c, Texture t, int queue)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = UIKit.SharedQuad;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = Assets.MakeTransparent("BS_Preview" + name, c, t, queue);
            return r;
        }

        void LateUpdate()
        {
            var body = XRPlatformHooks.BodyTracker;
            var tex = body != null ? body.Preview : null;
            bool ok = body != null && body.PersonPresent;
            bool want = tex && !(ok && Game.Flow.State == BoothState.Playing) && !Game.Flow.OperatorOpen;
            shown = Mathf.MoveTowards(shown, want ? 1f : 0f, Time.unscaledDeltaTime * 4f);
            root.gameObject.SetActive(shown > 0f);
            if (shown <= 0f || !tex) return;

            const float z = 0.5f, height = 0.2f; // a fifth of the screen
            var cam = Game.Rig.Cam;
            float vh = 2f * z * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), vw = vh * cam.aspect;
            float h = vh * height, w = h * tex.width / tex.height, pad = vh * 0.02f, line = vh * 0.006f;
            root.localPosition = new Vector3(vw * 0.5f - w * 0.5f - pad, -vh * 0.5f + h * 0.5f + pad - (1f - shown) * h * 1.3f, z);
            picture.transform.localScale = new Vector3(w, h, 1f);
            picture.transform.localPosition = new Vector3(0, 0, -0.001f);
            frame.transform.localScale = new Vector3(w + line * 2f, h + line * 2f, 1f);
            picture.sharedMaterial.mainTexture = tex;
            BrandColor.Apply(frame, ok ? new Color(0.25f, 0.9f, 0.45f, 1f) : new Color(1f, 0.7f, 0.2f, 1f));
        }
    }
}
