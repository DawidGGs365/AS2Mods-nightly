using System;
using System.Collections.Generic;
using Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FreeCam
{
    /// <summary>Reads the toggle key and flies the main camera while the free camera is on.</summary>
    public class FreeCamDriver : MonoBehaviour
    {
        public FreeCamDriver(IntPtr ptr) : base(ptr) { }

        /// <summary>True while flying: the player's movement and look are frozen (see Patches).</summary>
        internal static bool Active;

        private const float FastMultiplier = 4f, SlowMultiplier = 0.25f, MouseScale = 0.1f;

        private Camera? _cam;
        private CinemachineBrain? _brain;
        private bool _brainWasEnabled;
        private Transform? _parent;
        private Vector3 _localPos;
        private Quaternion _localRot;
        private float _yaw, _pitch, _speedScale = 1f;
        /// <summary>Game input maps we switched off while flying, with their previous state.</summary>
        private readonly List<(Rewired.ControllerMap map, bool wasEnabled)> _maps = new();

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            try
            {
                if (kb[Plugin.ToggleKey.Value].wasPressedThisFrame)
                {
                    if (Active) Exit(); else Enter();
                }
                if (Active && _cam == null) Reset(); // camera destroyed (scene change)
            }
            catch (Exception e) { Plugin.Log.LogError("Free camera failed: " + e); Reset(); }
        }

        private void LateUpdate()
        {
            if (!Active || _cam == null) return;
            var kb = Keyboard.current; var mouse = Mouse.current;
            if (kb == null) return;
            float dt = Time.unscaledDeltaTime; // works while the game is paused

            if (mouse != null)
            {
                var d = mouse.delta.ReadValue() * (Plugin.Sensitivity.Value * MouseScale);
                _yaw += d.x;
                _pitch = Mathf.Clamp(_pitch - d.y, -89f, 89f);
                float scroll = mouse.scroll.ReadValue().y;
                if (scroll != 0f) _speedScale = Mathf.Clamp(_speedScale * (scroll > 0 ? 1.15f : 1f / 1.15f), 0.1f, 10f);
            }

            var t = _cam.transform;
            t.rotation = Quaternion.Euler(_pitch, _yaw, 0f);

            var move = Vector3.zero;
            if (kb.wKey.isPressed) move += t.forward;
            if (kb.sKey.isPressed) move -= t.forward;
            if (kb.dKey.isPressed) move += t.right;
            if (kb.aKey.isPressed) move -= t.right;
            if (kb.eKey.isPressed || kb.spaceKey.isPressed) move += Vector3.up;
            if (kb.qKey.isPressed || kb.leftCtrlKey.isPressed) move -= Vector3.up;
            if (move == Vector3.zero) return;

            float speed = Plugin.Speed.Value * _speedScale;
            if (kb.leftShiftKey.isPressed) speed *= FastMultiplier;
            if (kb.leftAltKey.isPressed) speed *= SlowMultiplier;
            t.position += move.normalized * (speed * dt);
        }

        private void Enter()
        {
            _cam = Camera.main;
            if (_cam == null) return;
            var t = _cam.transform;
            _parent = t.parent;
            _localPos = t.localPosition;
            _localRot = t.localRotation;
            _brain = _cam.GetComponent<CinemachineBrain>();
            _brainWasEnabled = _brain != null && _brain.enabled;
            if (_brain != null) _brain.enabled = false;

            t.SetParent(null, true);
            var e = t.eulerAngles;
            _yaw = e.y;
            _pitch = e.x > 180f ? e.x - 360f : e.x;
            _speedScale = 1f;
            MuteGameInput();
            Active = true;
        }

        private void Exit()
        {
            if (_cam != null)
            {
                var t = _cam.transform;
                t.SetParent(_parent, false);
                t.localPosition = _localPos;
                t.localRotation = _localRot;
                if (_brain != null) _brain.enabled = _brainWasEnabled;
            }
            Reset();
        }

        /// <summary>
        /// The game reads keys through Rewired: without this, flying keys also sprint (Shift, sticks with sprint-on-toggle),
        /// crouch (Ctrl), jump (Space) and interact (E). The free camera itself reads the Input System, so it keeps working.
        /// </summary>
        private void MuteGameInput()
        {
            _maps.Clear();
            try
            {
                var player = FindObjectOfType<InputManager>()?.PlayerInput;
                if (player == null) return;
                var list = new Il2CppSystem.Collections.Generic.List<Rewired.ControllerMap>();
                player.controllers.maps.GetAllMaps(list);
                foreach (var m in list)
                {
                    if (m == null) continue;
                    _maps.Add((m, m.enabled));
                    m.enabled = false;
                }
            }
            catch (Exception e) { Plugin.Log.LogError("Muting game input failed: " + e); }
        }

        private void RestoreGameInput()
        {
            foreach (var (m, was) in _maps)
            {
                try { if (m != null) m.enabled = was; } catch { /* map destroyed */ }
            }
            _maps.Clear();
        }

        private void Reset()
        {
            RestoreGameInput();
            Active = false;
            _cam = null; _brain = null; _parent = null;
        }
    }
}
