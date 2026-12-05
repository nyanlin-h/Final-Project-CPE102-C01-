using UnityEngine;

namespace KMUTT.ARNav
{
    public enum AnchorKind { RoomSign, FloorDirectory, Poster }

    /// <summary>
    /// A real image in the building that the phone can recognise (virtual anchor): a printed calibration poster, or a sign.
    /// Transform convention (same as calibration posters): +Y = out of the wall toward the viewer, +Z = top of the sign.
    /// </summary>
    public class AnchorSign : MonoBehaviour
    {
        public string anchorId;
        [Tooltip("Name of the image in the XRReferenceImageLibrary, e.g. sign_1114")]
        public string referenceImageName;
        public AnchorKind kind = AnchorKind.RoomSign;
        public int floorLevel = 10;
        [Tooltip("Room / lift node this sign belongs to (used for 'You are at …').")]
        public string linkedNodeId;
        public string label;
        [Tooltip("Printed width of the sign in metres. Measure it on site - ARKit needs it to be correct.")]
        public float widthMeters = 0.45f;
        [Tooltip("Ticked once the position has been checked on site.")]
        public bool confirmed;

        [Tooltip("Rotate the sign's image in its own plane (degrees). Use 90 / -90 for vertical signs such as Room 1002.")]
        public float imageRollDegrees;

        /// <summary>Pose used for alignment: the sign transform rotated by imageRollDegrees around its normal (+Y).</summary>
        public Quaternion ImageRotation => transform.rotation * Quaternion.AngleAxis(imageRollDegrees, Vector3.up);

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            Gizmos.color = kind == AnchorKind.Poster ? new Color(1f, 0.2f, 0.3f) : kind == AnchorKind.FloorDirectory ? new Color(1f, 0.6f, 0.1f) : new Color(0.1f, 0.8f, 1f);
            Gizmos.matrix = Matrix4x4.TRS(transform.position, ImageRotation, Vector3.one);
            float h = kind == AnchorKind.FloorDirectory ? widthMeters * 1.5f : kind == AnchorKind.Poster ? widthMeters * 1.414f : widthMeters * 0.3f;
            Gizmos.DrawCube(Vector3.zero, new Vector3(widthMeters, 0.02f, h));
            Gizmos.DrawLine(Vector3.zero, Vector3.up * 0.6f);   // facing direction
            Gizmos.matrix = Matrix4x4.identity;
            UnityEditor.Handles.Label(transform.position + Vector3.up * 0.25f, referenceImageName);
        }
#endif
    }
}
