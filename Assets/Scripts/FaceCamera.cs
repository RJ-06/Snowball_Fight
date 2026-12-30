using UnityEngine;

/// <summary>
/// Keeps this object facing the local player's camera. Put it on a world-space canvas.
/// </summary>
public class FaceCamera : MonoBehaviour
{
    private Camera _camera;

    // LateUpdate so players and the camera have finished moving this frame.
    private void LateUpdate()
    {
        // Only the local player's camera is active, and it appears when that player spawns.
        if (_camera == null || !_camera.isActiveAndEnabled)
            _camera = Camera.main;

        // Match the camera's rotation rather than looking at it, so the UI isn't mirrored.
        if (_camera != null)
            transform.rotation = _camera.transform.rotation;
    }
}
