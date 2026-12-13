using System;
using System.Collections.Generic;
using UnityEngine;

namespace UI.Motion
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    [AddComponentMenu("UI/Motion/Screen Motion")]
    public class UiScreenMotion : MonoBehaviour
    {
        [Header("Root")]
        [SerializeField] private RootMotion _root = new RootMotion();
        [Header("Sequence")]
        [SerializeField] private SequenceMotion _sequence = new SequenceMotion();

        private readonly UiMotionPlayer _player = new UiMotionPlayer();
        private readonly List<UiElementMotion> _solos = new List<UiElementMotion>();
        private readonly List<RectTransform> _sequenceTargets = new List<RectTransform>();

        public float CloseLength { get; private set; }

        private void Reset()
        {
            _root.SetTarget(transform as RectTransform);
        }

        private void Awake()
        {
            if (_root.Target == null)
                _root.SetTarget(transform as RectTransform);
        }

        private void OnDisable()
        {
            Stop();
        }

        public void Stop()
        {
            _player.Stop();
        }

        public void PlayOpen()
        {
            if (!Application.isPlaying)
                return;

            Canvas.ForceUpdateCanvases();
            _player.Stop();
            PlayRoot(true);
            PlaySequence(true);
            PlaySolos(true);
        }

        public float PlayClose()
        {
            if (!Application.isPlaying)
            {
                CloseLength = 0f;
                return 0f;
            }

            Canvas.ForceUpdateCanvases();
            _player.Stop();
            float time = 0f;
            time = Mathf.Max(time, PlayRoot(false));
            time = Mathf.Max(time, PlaySequence(false));
            time = Mathf.Max(time, PlaySolos(false));
            CloseLength = time;
            return time;
        }

        [ContextMenu("Play Open")]
        private void PreviewOpen()
        {
            PlayOpen();
        }

        [ContextMenu("Play Close")]
        private void PreviewClose()
        {
            PlayClose();
        }

        public void ShowImmediate()
        {
            _player.Stop();
            if (_root.Target != null)
                _player.Show(_root.Target);

            CollectSequenceTargets();
            for (int i = 0; i < _sequenceTargets.Count; i++)
                _player.Show(_sequenceTargets[i]);

            CollectSolos(true);
            for (int i = 0; i < _solos.Count; i++)
                _player.Show(_solos[i].Target);
        }

        private float PlayRoot(bool open)
        {
            RectTransform target = _root.Target;
            if (target == null)
                return 0f;

            bool animate = open ? _root.AnimateOnOpen : _root.AnimateOnClose;
            if (!animate)
            {
                if (open)
                    _player.Show(target);
                return 0f;
            }

            return _player.Play(
                target,
                open ? _root.OpenMotion : _root.CloseMotion,
                open ? _root.OpenDuration : _root.CloseDuration,
                open ? _root.OpenCurve : _root.CloseCurve,
                0f,
                open,
                _root.SlideDistance,
                _root.RotateAngle,
                _root.MovementOrigin,
                _root.MovementDestination,
                _root.Loop(open));
        }

        private float PlaySequence(bool open)
        {
            CollectSequenceTargets();
            RemoveRootOwned(open);
            int count = _sequenceTargets.Count;
            if (count == 0)
                return 0f;

            if (!_sequence.Animate(open))
            {
                if (open)
                {
                    for (int i = 0; i < count; i++)
                        _player.Show(_sequenceTargets[i]);
                }

                return 0f;
            }

            float time = 0f;
            for (int i = 0; i < count; i++)
            {
                int index = open ? i : count - 1 - i;
                float length = _player.Play(
                    _sequenceTargets[index],
                    _sequence.Motion,
                    _sequence.Duration,
                    _sequence.Curve,
                    i * _sequence.Delay,
                    open,
                    _sequence.SlideDistance,
                    _sequence.RotateAngle,
                    _sequence.MovementOrigin,
                    _sequence.MovementDestination,
                    _sequence.Loop);
                time = Mathf.Max(time, length);
            }

            return time;
        }

        private float PlaySolos(bool open)
        {
            CollectSolos(open);
            float time = 0f;
            for (int i = 0; i < _solos.Count; i++)
            {
                UiElementMotion item = _solos[i];
                bool animate = open ? item.AnimateOnOpen : item.AnimateOnClose;
                if (!animate)
                {
                    if (open)
                        _player.Show(item.Target);
                    continue;
                }

                float length = _player.Play(
                    item.Target,
                    open ? item.OpenMotion : item.CloseMotion,
                    open ? item.OpenDuration : item.CloseDuration,
                    open ? item.OpenCurve : item.CloseCurve,
                    open ? item.OpenDelay : item.CloseDelay,
                    open,
                    item.SlideDistance,
                    item.RotateAngle,
                    item.MovementOrigin,
                    item.MovementDestination,
                    item.Loop(open));
                time = Mathf.Max(time, length);
            }

            return time;
        }

        private void CollectSequenceTargets()
        {
            _sequenceTargets.Clear();
            RectTransform[] items = _sequence.Items;
            if (items == null)
                return;

            for (int i = 0; i < items.Length; i++)
            {
                RectTransform item = items[i];
                if (item != null && item.gameObject.activeInHierarchy)
                    _sequenceTargets.Add(item);
            }
        }

        private void CollectSolos(bool open)
        {
            _solos.Clear();
            GetComponentsInChildren(true, _solos);
            for (int i = _solos.Count - 1; i >= 0; i--)
            {
                UiElementMotion item = _solos[i];
                if (!item.isActiveAndEnabled || SequenceOwns(item.Target, open) || RootOwns(item.Target, open))
                    _solos.RemoveAt(i);
            }
        }

        private bool SequenceOwns(RectTransform target, bool open)
        {
            if (target == null || !_sequence.Animate(open))
                return false;

            RectTransform[] items = _sequence.Items;
            if (items == null)
                return false;

            for (int i = 0; i < items.Length; i++)
            {
                if (items[i] == target)
                    return true;
            }

            return false;
        }

        private bool RootOwns(RectTransform target, bool open)
        {
            if (target == null || target != _root.Target)
                return false;

            return open ? _root.AnimateOnOpen : _root.AnimateOnClose;
        }

        private void RemoveRootOwned(bool open)
        {
            for (int i = _sequenceTargets.Count - 1; i >= 0; i--)
            {
                if (RootOwns(_sequenceTargets[i], open))
                    _sequenceTargets.RemoveAt(i);
            }
        }

        [Serializable]
        private sealed class RootMotion
        {
            [Tooltip("Rect that animates with the page. Defaults to this object.")]
            [SerializeField] private RectTransform _target;
            [SerializeField] private bool _animateOnOpen;
            [SerializeField] private bool _animateOnClose;
            [Header("Open")]
            [SerializeField] private UiMotionType _openMotion = UiMotionType.Fade;
            [Tooltip("Keeps playing while this page is open. Rotate spins continuously. Other motions go back and forth.")]
            [SerializeField] private bool _loopOnOpen;
            [SerializeField, Min(0f)] private float _openDuration = 0.3f;
            [Tooltip("Scale, Fade + Scale, and Flip use this curve as size. 0 is hidden and 1 is normal. Opening plays from the first key to the last, and closing plays back. Other motions use it as easing.")]
            [SerializeField] private AnimationCurve _openCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
            [Header("Close")]
            [SerializeField] private UiMotionType _closeMotion = UiMotionType.Fade;
            [Tooltip("Keeps playing while this page is open. Rotate spins continuously. Other motions go back and forth.")]
            [SerializeField] private bool _loopOnClose;
            [SerializeField, Min(0f)] private float _closeDuration = 0.25f;
            [Tooltip("Scale, Fade + Scale, and Flip use this curve as size. 0 is hidden and 1 is normal. Opening plays from the first key to the last, and closing plays back. Other motions use it as easing.")]
            [SerializeField] private AnimationCurve _closeCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
            [Tooltip("Travel distance for slide motions. 0 uses the rect size.")]
            [SerializeField, Min(0f)] private float _slideDistance = 200f;
            [Tooltip("Rotate starts this many degrees away from the object's rotation and turns back to it.")]
            [SerializeField] private float _rotateAngle = 15f;
            [Header("Movement")]
            [SerializeField] private RectTransform _movementOrigin;
            [SerializeField] private RectTransform _movementDestination;

            public RectTransform Target => _target;
            public bool AnimateOnOpen => _animateOnOpen;
            public bool AnimateOnClose => _animateOnClose;
            public UiMotionType OpenMotion => _openMotion;
            public UiMotionType CloseMotion => _closeMotion;

            public bool Loop(bool open)
            {
                return open ? _loopOnOpen : _loopOnClose;
            }
            public float OpenDuration => _openDuration;
            public float CloseDuration => _closeDuration;
            public AnimationCurve OpenCurve => _openCurve;
            public AnimationCurve CloseCurve => _closeCurve;
            public float SlideDistance => _slideDistance;
            public float RotateAngle => _rotateAngle;
            public RectTransform MovementOrigin => _movementOrigin;
            public RectTransform MovementDestination => _movementDestination;

            public void SetTarget(RectTransform target)
            {
                _target = target;
            }
        }

        [Serializable]
        private sealed class SequenceMotion
        {
            [SerializeField] private bool _animateOnOpen = true;
            [SerializeField] private bool _animateOnClose = true;
            [Tooltip("Shared by every item in the list. Close plays the same motion back.")]
            [SerializeField] private UiMotionType _motion = UiMotionType.SlideFromBottom;
            [Tooltip("Keeps playing while this page is open. Rotate spins continuously. Other motions go back and forth.")]
            [SerializeField] private bool _loop;
            [SerializeField, Min(0f)] private float _duration = 0.3f;
            [Tooltip("Scale, Fade + Scale, and Flip use this curve as size. 0 is hidden and 1 is normal. Opening plays from the first key to the last, and closing plays back. Other motions use it as easing.")]
            [SerializeField] private AnimationCurve _curve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
            [Tooltip("Wait between each item. The first item starts immediately.")]
            [SerializeField, Min(0f)] private float _delay = 0.08f;
            [Tooltip("Travel distance for slide motions. 0 uses the rect size.")]
            [SerializeField, Min(0f)] private float _slideDistance = 200f;
            [Tooltip("Rotate starts this many degrees away from the object's rotation and turns back to it.")]
            [SerializeField] private float _rotateAngle = 15f;
            [Header("Movement")]
            [SerializeField] private RectTransform _movementOrigin;
            [SerializeField] private RectTransform _movementDestination;
            [Header("Items")]
            [SerializeField] private RectTransform[] _items = Array.Empty<RectTransform>();

            public UiMotionType Motion => _motion;
            public bool Loop => _loop;
            public float Duration => _duration;
            public AnimationCurve Curve => _curve;
            public float Delay => _delay;
            public float SlideDistance => _slideDistance;
            public float RotateAngle => _rotateAngle;
            public RectTransform MovementOrigin => _movementOrigin;
            public RectTransform MovementDestination => _movementDestination;
            public RectTransform[] Items => _items;

            public bool Animate(bool open)
            {
                return open ? _animateOnOpen : _animateOnClose;
            }
        }
    }
}
