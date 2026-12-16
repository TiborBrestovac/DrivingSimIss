
using UnityEngine;
using UnityEngine.InputSystem;

public class MirrorLook : MonoBehaviour
{
    public Transform firstPersonCamera;

    [Header("Mirror angles")]
    public float leftAngle = -55f;
    public float rightAngle = 55f;
    public float centerAngle = 0f;

    [Header("Camera movement")]
    public float rotationSpeed = 8f;

    private Quaternion originalRotation;
    private Quaternion targetRotation;

    void Start()
    {
        originalRotation = firstPersonCamera.localRotation;
        targetRotation = originalRotation;
    }

    void Update()
    {
        if (Keyboard.current == null) return;

        if (Keyboard.current.gKey.isPressed)
        {
            targetRotation = originalRotation *
                Quaternion.Euler(0, leftAngle, 0);
        }
        else if (Keyboard.current.hKey.isPressed)
        {
            targetRotation = originalRotation *
                Quaternion.Euler(-10, centerAngle, 0);
        }
        else if (Keyboard.current.jKey.isPressed)
        {
            targetRotation = originalRotation *
                Quaternion.Euler(0, rightAngle, 0);
        }
        else
        {
            targetRotation = originalRotation;
        }
    }

    void LateUpdate()
    {
        firstPersonCamera.localRotation =
            Quaternion.Slerp(
                firstPersonCamera.localRotation,
                targetRotation,
                rotationSpeed * Time.deltaTime
            );
    }
}
