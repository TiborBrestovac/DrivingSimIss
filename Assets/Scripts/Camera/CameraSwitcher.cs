using UnityEngine;
using UnityEngine.InputSystem;
using DrivingSim;

public class CameraSwitcher : MonoBehaviour
{
    public Camera thirdPersonCamera;
    public Camera firstPersonCamera;

    private CameraRig cameraRig;
    private bool isFirstPerson = false;

    void Start()
    {
        cameraRig = thirdPersonCamera.GetComponent<CameraRig>();
        SetCamera(false);
    }

    void Update()
    {
        if (Keyboard.current != null &&
            Keyboard.current.cKey.wasPressedThisFrame)
        {
            isFirstPerson = !isFirstPerson;
            SetCamera(isFirstPerson);

            Debug.Log("First Person: " + isFirstPerson);
        }
    }

    void SetCamera(bool firstPerson)
    {
        thirdPersonCamera.enabled = !firstPerson;
        firstPersonCamera.enabled = firstPerson;

        if (cameraRig != null)
            cameraRig.enabled = !firstPerson;
    }
}