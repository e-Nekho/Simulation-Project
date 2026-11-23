using UnityEngine;
using UnityEngine.InputSystem;

namespace Simulation.UI
{
    /// <summary>
    /// Камера наблюдателя: WASD/стрелки — сдвиг, Q/E — поворот, колесо — приближение,
    /// правая кнопка мыши — вращение, F — следовать за выбранным жителем.
    /// </summary>
    public class CameraRig : MonoBehaviour
    {
        public Vector3 focus;
        public float distance = 45f;
        public float yaw;
        public float pitch = 50f;
        public bool follow;
        public float panSpeed = 20f;

        void Start()
        {
            var fwd = transform.forward;
            if (Physics.Raycast(transform.position, fwd, out var hit, 500f)) focus = hit.point;
            else focus = transform.position + fwd * distance;
            distance = Vector3.Distance(transform.position, focus);
            var e = transform.rotation.eulerAngles;
            yaw = e.y;
            pitch = e.x;
        }

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb != null)
            {
                var move = Vector3.zero;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move.z += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move.z -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move.x += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move.x -= 1f;
                if (kb.qKey.isPressed) yaw -= 70f * dt;
                if (kb.eKey.isPressed) yaw += 70f * dt;
                if (kb.fKey.wasPressedThisFrame) follow = !follow;
                if (move != Vector3.zero)
                {
                    follow = false;
                    var rot = Quaternion.Euler(0f, yaw, 0f);
                    focus += rot * move.normalized * panSpeed * dt * Mathf.Max(0.4f, distance / 45f);
                }
            }
            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f) distance = Mathf.Clamp(distance * (scroll > 0 ? 0.9f : 1.1f), 6f, 250f);
                if (mouse.rightButton.isPressed)
                {
                    var d = mouse.delta.ReadValue();
                    yaw += d.x * 0.25f;
                    pitch = Mathf.Clamp(pitch - d.y * 0.25f, 15f, 85f);
                }
            }

            var overlay = NeedsOverlay.Instance;
            if (follow && overlay != null && overlay.selected != null)
                focus = Vector3.Lerp(focus, overlay.selected.transform.position, dt * 4f);

            var q = Quaternion.Euler(pitch, yaw, 0f);
            transform.position = focus - q * Vector3.forward * distance;
            transform.rotation = q;
        }
    }
}
