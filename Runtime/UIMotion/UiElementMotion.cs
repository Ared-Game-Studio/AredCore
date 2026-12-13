using UnityEngine;

namespace UI.Motion
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    [AddComponentMenu("UI/Motion/Element Motion")]
    public class UiElementMotion : MonoBehaviour
    {
        [Header("Open")]
        [SerializeField] private bool _animateOnOpen = true;
        [SerializeField] private UiMotionType _openMotion = UiMotionType.SlideFromBottom;
        [Tooltip("Keeps playing while this object is active. Rotate spins continuously. Other motions go back and forth.")]
        [SerializeField] private bool _loopOnOpen;
        [SerializeField, Min(0f)] private float _openDuration = 0.3f;
        [Tooltip("Scale, Fade + Scale, and Flip use this curve as size. 0 is hidden and 1 is normal. Opening plays from the first key to the last, and closing plays back. Other motions use it as easing.")]
        [SerializeField] private AnimationCurve _openCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        [SerializeField, Min(0f)] private float _openDelay;

        [Header("Close")]
        [SerializeField] private bool _animateOnClose = true;
        [SerializeField] private UiMotionType _closeMotion = UiMotionType.SlideFromBottom;
        [Tooltip("Keeps playing while this object is active. Rotate spins continuously. Other motions go back and forth.")]
        [SerializeField] private bool _loopOnClose;
        [SerializeField, Min(0f)] private float _closeDuration = 0.25f;
        [Tooltip("Scale, Fade + Scale, and Flip use this curve as size. 0 is hidden and 1 is normal. Opening plays from the first key to the last, and closing plays back. Other motions use it as easing.")]
        [SerializeField] private AnimationCurve _closeCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        [SerializeField, Min(0f)] private float _closeDelay;

        [Tooltip("Travel distance for slide motions. 0 uses the rect size.")]
        [SerializeField, Min(0f)] private float _slideDistance = 200f;
        [Tooltip("Rotate starts this many degrees away from the object's rotation and turns back to it.")]
        [SerializeField] private float _rotateAngle = 15f;
        [Header("Movement")]
        [SerializeField] private RectTransform _movementOrigin;
        [SerializeField] private RectTransform _movementDestination;

        private readonly UiMotionPlayer _player = new UiMotionPlayer();

        public RectTransform Target => transform as RectTransform;
        public bool AnimateOnOpen => _animateOnOpen;
        public bool AnimateOnClose => _animateOnClose;
        public UiMotionType OpenMotion => _openMotion;
        public float OpenDuration => _openDuration;

        public bool Loop(bool open)
        {
            return open ? _loopOnOpen : _loopOnClose;
        }
        public AnimationCurve OpenCurve => _openCurve;
        public float OpenDelay => _openDelay;
        public UiMotionType CloseMotion => _closeMotion;
        public float CloseDuration => _closeDuration;
        public AnimationCurve CloseCurve => _closeCurve;
        public float CloseDelay => _closeDelay;
        public float SlideDistance => _slideDistance;
        public float RotateAngle => _rotateAngle;
        public RectTransform MovementOrigin => _movementOrigin;
        public RectTransform MovementDestination => _movementDestination;

        private void OnEnable()
        {
            if (!Application.isPlaying)
                return;

            UiScreenMotion screenMotion = GetComponentInParent<UiScreenMotion>();
            if (screenMotion != null && screenMotion.isActiveAndEnabled)
                return;

            _player.Play(Target, _openMotion, _openDuration, _openCurve, _openDelay, true, _slideDistance, _rotateAngle, _movementOrigin, _movementDestination, _loopOnOpen);
        }

        private void OnDisable()
        {
            _player.Stop();
        }
    }
}
