using UnityEngine;

/// <summary>
/// First-person exploration controller with clamped vertical look, sprinting, jumping,
/// and Escape-key cursor toggling for exploring the infinite procedural world.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : MonoBehaviour
{
    public float walkSpeed = 8.0f;
    public float runSpeed = 20.0f;
    public float jumpForce = 5.0f;
    public float gravity = -18.0f;
    public float mouseSensitivity = 2.5f;
    public LayerMask groundLayer = ~0;

    private CharacterController characterController;
    private Transform cameraTransform;
    private Vector3 velocity;
    private float cameraPitch;
    private bool cursorLocked = true;

    private void Start()
    {
        characterController = GetComponent<CharacterController>();
        Camera cam = GetComponentInChildren<Camera>();
        cameraTransform = cam != null ? cam.transform : (Camera.main != null ? Camera.main.transform : null);
        SetCursorLock(true);
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            SetCursorLock(!cursorLocked);
        }
        else if (!cursorLocked && Input.GetMouseButtonDown(0))
        {
            SetCursorLock(true);
        }

        if (characterController == null || !characterController.enabled)
        {
            return;
        }

        bool isGrounded = characterController.isGrounded ||
                          Physics.Raycast(transform.position, Vector3.down, characterController.height * 0.5f + 0.25f, groundLayer);

        if (isGrounded && velocity.y < 0f)
        {
            velocity.y = -2f;
        }

        float moveSpeed = Input.GetKey(KeyCode.LeftShift) ? runSpeed : walkSpeed;
        float moveX = Input.GetAxis("Horizontal") * moveSpeed;
        float moveZ = Input.GetAxis("Vertical") * moveSpeed;

        if (isGrounded && Input.GetButtonDown("Jump"))
        {
            velocity.y = Mathf.Sqrt(jumpForce * -2f * gravity);
        }

        velocity.y += gravity * Time.deltaTime;

        Vector3 move = transform.right * moveX + transform.forward * moveZ + Vector3.up * velocity.y;
        characterController.Move(move * Time.deltaTime);

        if (cursorLocked)
        {
            float mouseX = Input.GetAxis("Mouse X") * mouseSensitivity;
            float mouseY = Input.GetAxis("Mouse Y") * mouseSensitivity;

            transform.Rotate(Vector3.up * mouseX);

            if (cameraTransform != null)
            {
                cameraPitch = Mathf.Clamp(cameraPitch - mouseY, -85f, 85f);
                cameraTransform.localEulerAngles = new Vector3(cameraPitch, 0f, 0f);
            }
        }
    }

    private void SetCursorLock(bool locked)
    {
        cursorLocked = locked;
        Cursor.visible = !locked;
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
    }
}
