using UnityEngine;
using UnityEngine.InputSystem;

namespace HollowGlow
{
    // First-person walking: WASD to move, mouse to look, Shift to sprint, Space to jump.
    // Click the Game view to capture the cursor, Esc to release it.
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        [SerializeField] private Transform _cameraPivot;
        [SerializeField] private float _walkSpeed = 3.5f;
        [SerializeField] private float _sprintSpeed = 6f;
        [SerializeField] private float _jumpHeight = 1f;
        [SerializeField] private float _gravity = -20f;
        [SerializeField] private float _mouseSensitivity = 0.1f;

        private CharacterController _controller;
        private float _pitch;
        private float _verticalVelocity;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (keyboard == null || mouse == null) return;

            if (mouse.leftButton.wasPressedThisFrame) Cursor.lockState = CursorLockMode.Locked;
            if (keyboard.escapeKey.wasPressedThisFrame) Cursor.lockState = CursorLockMode.None;
            Cursor.visible = Cursor.lockState != CursorLockMode.Locked;

            if (Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 look = mouse.delta.ReadValue() * _mouseSensitivity;
                transform.Rotate(0, look.x, 0);
                _pitch = Mathf.Clamp(_pitch - look.y, -85f, 85f);
                _cameraPivot.localRotation = Quaternion.Euler(_pitch, 0, 0);
            }

            Vector2 input = Vector2.zero;
            if (keyboard.wKey.isPressed) input.y += 1;
            if (keyboard.sKey.isPressed) input.y -= 1;
            if (keyboard.dKey.isPressed) input.x += 1;
            if (keyboard.aKey.isPressed) input.x -= 1;
            input = Vector2.ClampMagnitude(input, 1);

            float speed = keyboard.leftShiftKey.isPressed ? _sprintSpeed : _walkSpeed;
            Vector3 move = (transform.right * input.x + transform.forward * input.y) * speed;

            if (_controller.isGrounded)
            {
                // Small downward push keeps the controller glued to bumpy cave floors.
                _verticalVelocity = -2f;
                if (keyboard.spaceKey.wasPressedThisFrame)
                    _verticalVelocity = Mathf.Sqrt(_jumpHeight * -2f * _gravity);
            }
            _verticalVelocity += _gravity * Time.deltaTime;
            move.y = _verticalVelocity;

            _controller.Move(move * Time.deltaTime);
        }

        // Moving a CharacterController directly needs it switched off for a moment.
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            _controller.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            _controller.enabled = true;
            _verticalVelocity = 0;
        }
    }
}
