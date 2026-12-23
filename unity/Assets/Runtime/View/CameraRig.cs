using System.Collections;
using UnityEngine;

namespace Cantine.View
{
    /// Caméra orthographique en vue isométrique (portage de la caméra de game_view.gd) : elle vise un point
    /// du sol, tourne autour par crans de 45° (Q, E) ou librement (clic droit glissé), s'incline, zoome à la
    /// molette et se déplace aux flèches ou au clic molette.
    public sealed class CameraRig : MonoBehaviour
    {
        public const float ZoomMin = 8f, ZoomMax = 46f, ZoomStep = 1.5f;
        public const float TiltMin = 0.45f, TiltMax = 2.6f;
        public const float Distance = 60f;

        public Camera cam;
        public Vector3 target;
        public float zoom = 17f;     // hauteur de vue en mètres
        public float tilt = 0.85f;   // hauteur de la caméra pour 1 m de recul : plus grand = plus plongeant
        public float angle = 45f;    // en degrés, autour de la verticale
        public Vector2 boardMin, boardMax; // bornes du point visé (repère Unity x, z)
        public bool inputEnabled = true;
        public bool pointerBlocked;   // souris sur l'interface : ni molette ni glissé
        public float shake;           // secousse (impact), qui s'amortit d'elle-même

        public System.Action<float> onAngle; // la salle abaisse les murs côté caméra
        public System.Action<float> onZoom;  // les pions ajustent leur contour

        Coroutine snap;
        Vector3 dragFrom;
        bool rightDrag, dragged;
        float lastAngle = float.NaN, lastZoom = float.NaN;

        public static CameraRig Create(Vector3 target)
        {
            var go = new GameObject("Caméra");
            go.tag = "MainCamera";
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            cam.nearClipPlane = 1f; cam.farClipPlane = 200f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Bd.Hex("3b2f4a");
            var rig = go.AddComponent<CameraRig>();
            rig.cam = cam;
            rig.target = target;
            rig.Apply();
            return rig;
        }

        public Vector3 Offset
        {
            get
            {
                float a = angle * Mathf.Deg2Rad;
                return new Vector3(Mathf.Sin(a), tilt, -Mathf.Cos(a)).normalized * Distance;
            }
        }

        public void Apply()
        {
            cam.orthographicSize = zoom / 2f;
            var jolt = shake > 0f ? Random.insideUnitSphere * shake : Vector3.zero;
            transform.position = target + Offset + jolt;
            transform.rotation = Quaternion.LookRotation(target - (target + Offset), Vector3.up);
            if (angle != lastAngle) { lastAngle = angle; onAngle?.Invoke(angle); }
            if (zoom != lastZoom) { lastZoom = zoom; onZoom?.Invoke(zoom); }
        }

        /// Clic droit sans glisser : le jeu s'en sert pour désélectionner.
        public bool RightClicked { get; private set; }

        public void Rotate(int direction)
        {
            if (snap != null) StopCoroutine(snap);
            float goal = Mathf.Round((angle + 45f * direction) / 45f) * 45f;
            snap = StartCoroutine(SnapTo(goal));
        }

        IEnumerator SnapTo(float goal)
        {
            float from = angle;
            for (float t = 0; t < 0.25f; t += Time.unscaledDeltaTime)
            {
                angle = Mathf.Lerp(from, goal, Tween.SineInOut(t / 0.25f));
                Apply();
                yield return null;
            }
            angle = Mathf.Repeat(goal, 360f);
            Apply();
            snap = null;
        }

        /// Recentre doucement la vue sur un point (pion qui joue).
        public void Focus(Vector3 p, float time = 0.35f)
        {
            StopCoroutine(nameof(FocusRun));
            StartCoroutine(FocusRun(Clamp(new Vector3(p.x, 0, p.z)), time));
        }

        IEnumerator FocusRun(Vector3 goal, float time)
        {
            var from = target;
            for (float t = 0; t < time; t += Time.unscaledDeltaTime)
            {
                target = Vector3.Lerp(from, goal, Tween.SineInOut(t / time));
                Apply();
                yield return null;
            }
            target = goal;
            Apply();
        }

        Vector3 Clamp(Vector3 p) => new Vector3(Mathf.Clamp(p.x, boardMin.x, boardMax.x), 0, Mathf.Clamp(p.z, boardMin.y, boardMax.y));

        /// Point du sol (hauteur h) sous la souris.
        public bool GroundPoint(Vector3 screen, float h, out Vector3 hit)
        {
            var ray = cam.ScreenPointToRay(screen);
            var plane = new Plane(Vector3.up, new Vector3(0, h, 0));
            if (plane.Raycast(ray, out float d)) { hit = ray.GetPoint(d); return true; }
            hit = Vector3.zero;
            return false;
        }

        void Update()
        {
            RightClicked = false;
            float dt = Time.unscaledDeltaTime;
            if (shake > 0f) { shake = Mathf.Max(0f, shake - dt * 0.6f); Apply(); }
            if (!inputEnabled) return;
            // Molette : zoom, si la souris n'est pas sur l'interface (le jeu coupe inputEnabled sinon).
            float wheel = Input.mouseScrollDelta.y;
            if (wheel != 0f && !pointerBlocked) { zoom = Mathf.Clamp(zoom - Mathf.Sign(wheel) * ZoomStep, ZoomMin, ZoomMax); Apply(); }
            if (Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.A)) Rotate(-1);
            if (Input.GetKeyDown(KeyCode.E)) Rotate(1);
            if (Input.GetKeyDown(KeyCode.PageUp)) { tilt = Mathf.Clamp(tilt + 0.25f, TiltMin, TiltMax); Apply(); }
            if (Input.GetKeyDown(KeyCode.PageDown)) { tilt = Mathf.Clamp(tilt - 0.25f, TiltMin, TiltMax); Apply(); }
            // Flèches : déplacement dans le repère de l'écran.
            var move = new Vector2((Input.GetKey(KeyCode.RightArrow) ? 1 : 0) - (Input.GetKey(KeyCode.LeftArrow) ? 1 : 0),
                                   (Input.GetKey(KeyCode.UpArrow) ? 1 : 0) - (Input.GetKey(KeyCode.DownArrow) ? 1 : 0));
            if (move != Vector2.zero)
            {
                var right = transform.right; right.y = 0; right.Normalize();
                var fwd = transform.forward; fwd.y = 0; fwd.Normalize();
                target = Clamp(target + (right * move.x + fwd * move.y) * 18f * dt);
                Apply();
            }
            // Clic droit glissé : rotation libre (horizontal) et inclinaison (vertical).
            if (Input.GetMouseButtonDown(1) && !pointerBlocked) { rightDrag = true; dragged = false; dragFrom = Input.mousePosition; }
            if (rightDrag && Input.GetMouseButton(1))
            {
                var d = Input.mousePosition - dragFrom;
                if (d.magnitude > 4f) dragged = true;
                if (dragged)
                {
                    if (snap != null) { StopCoroutine(snap); snap = null; }
                    angle = Mathf.Repeat(angle - d.x * 0.4f, 360f);
                    tilt = Mathf.Clamp(tilt - d.y * 0.006f, TiltMin, TiltMax);
                    dragFrom = Input.mousePosition;
                    Apply();
                }
            }
            if (rightDrag && Input.GetMouseButtonUp(1))
            {
                rightDrag = false;
                if (!dragged) RightClicked = true;
            }
            if (Input.GetMouseButtonUp(2)) panning = false;
            // Clic molette glissé : la salle suit la souris.
            if (Input.GetMouseButton(2) && (!pointerBlocked || panning))
            {
                if (Input.GetMouseButtonDown(2)) { panning = true; GroundPoint(Input.mousePosition, 0, out panFrom); }
                else if (GroundPoint(Input.mousePosition, 0, out var now))
                {
                    target = Clamp(target + (panFrom - now));
                    Apply();
                    GroundPoint(Input.mousePosition, 0, out panFrom);
                }
            }
        }

        Vector3 panFrom;
        bool panning;
    }
}
