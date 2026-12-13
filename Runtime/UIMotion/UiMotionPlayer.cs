using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

namespace UI.Motion
{
    public sealed class UiMotionPlayer
    {
        private readonly Dictionary<RectTransform, Pose> _poses = new Dictionary<RectTransform, Pose>();

        public void Stop()
        {
            foreach (KeyValuePair<RectTransform, Pose> pair in _poses)
            {
                if (pair.Key != null)
                    Kill(pair.Key);
            }
        }

        public void Show(RectTransform target)
        {
            if (target == null || !_poses.TryGetValue(target, out Pose pose))
                return;

            Kill(target);
            ApplyRest(target, pose);
        }

        public float Play(RectTransform target, UiMotionType type, float duration, AnimationCurve curve, float delay, bool open, float slideDistance, float rotateAngle, RectTransform movementOrigin, RectTransform movementDestination, bool loop)
        {
            if (target == null)
                return 0f;

            GetGroup(target);
            Pose pose = GetPose(target);
            Kill(target);
            duration = Mathf.Max(0f, duration);
            delay = Mathf.Max(0f, delay);

            if (open)
                ApplyHidden(target, pose, type, slideDistance, rotateAngle, curve, movementOrigin, movementDestination);
            LockInput(target);

            if (duration <= 0f)
            {
                if (open)
                {
                    ApplyShown(target, pose, type, curve, movementDestination);
                    Unlock(target);
                }
                else
                    ApplyHidden(target, pose, type, slideDistance, rotateAngle, curve, movementOrigin, movementDestination);
                return 0f;
            }

            Tween tween = CreateTween(target, pose, type, duration, curve, open, slideDistance, rotateAngle, movementOrigin, movementDestination, loop);
            tween.SetDelay(delay).SetLink(target.gameObject);
            if (loop)
            {
                tween.SetLoops(-1, type == UiMotionType.Rotate ? LoopType.Restart : LoopType.Yoyo);
                Unlock(target);
            }
            else
            {
                tween.OnComplete(() =>
                {
                    if (open)
                        Unlock(target);
                });
            }

            return delay + duration;
        }

        private Pose GetPose(RectTransform target)
        {
            if (_poses.TryGetValue(target, out Pose pose))
                return pose;

            CanvasGroup group = target.GetComponent<CanvasGroup>();
            pose = new Pose
            {
                Position = target.anchoredPosition,
                Scale = target.localScale,
                Euler = target.localEulerAngles,
                Alpha = group != null ? group.alpha : 1f
            };
            _poses.Add(target, pose);
            return pose;
        }

        private Tween CreateTween(RectTransform target, Pose pose, UiMotionType type, float duration, AnimationCurve curve, bool open, float slideDistance, float rotateAngle, RectTransform movementOrigin, RectTransform movementDestination, bool loop)
        {
            AnimationCurve ease = ResolveCurve(curve);
            switch (type)
            {
                case UiMotionType.Fade:
                    float alpha = open ? pose.Alpha : 0f;
                    CanvasGroup fadeGroup = GetGroup(target);
                    return DOTween.To(() => fadeGroup.alpha, value => fadeGroup.alpha = value, alpha, duration).SetEase(ease).SetTarget(fadeGroup);
                case UiMotionType.Scale:
                    return ScaleTween(target, pose, curve, duration, open, false);
                case UiMotionType.FadeScale:
                    return ScaleTween(target, pose, curve, duration, open, true);
                case UiMotionType.Rotate:
                    if (loop)
                        return SpinTween(target, pose, duration, rotateAngle);
                    Vector3 rotation = open ? pose.Euler : pose.Euler + new Vector3(0f, 0f, rotateAngle);
                    return DOTween.To(() => target.localEulerAngles, value => target.localEulerAngles = value, rotation, duration).SetEase(ease).SetTarget(target);
                case UiMotionType.FlipHorizontal:
                    return FlipTween(target, pose, curve, duration, open, true);
                case UiMotionType.FlipVertical:
                    return FlipTween(target, pose, curve, duration, open, false);
                case UiMotionType.Movement:
                    Vector2 from = MovementPoint(target, open ? movementOrigin : movementDestination, pose.Position);
                    Vector2 to = MovementPoint(target, open ? movementDestination : movementOrigin, pose.Position);
                    target.anchoredPosition = from;
                    return DOTween.To(() => target.anchoredPosition, value => target.anchoredPosition = value, to, duration).SetEase(ease).SetTarget(target);
                default:
                    Vector2 position = open ? pose.Position : HiddenPosition(target, pose, type, slideDistance);
                    Tween move = DOTween.To(() => target.anchoredPosition, value => target.anchoredPosition = value, position, duration).SetEase(ease).SetTarget(target);
                    if (!IsFadeSlide(type))
                        return move;

                    float slideAlpha = open ? pose.Alpha : 0f;
                    CanvasGroup slideGroup = GetGroup(target);
                    Tween fade = DOTween.To(() => slideGroup.alpha, value => slideGroup.alpha = value, slideAlpha, duration).SetEase(ease).SetTarget(slideGroup);
                    return DOTween.Sequence().Join(move).Join(fade).SetTarget(target);
            }
        }

        private Tween SpinTween(RectTransform target, Pose pose, float duration, float rotateAngle)
        {
            float direction = rotateAngle < 0f ? -1f : 1f;
            float angle = pose.Euler.z;
            target.localEulerAngles = pose.Euler;
            return DOTween.To(() => angle, value =>
            {
                angle = value;
                Vector3 euler = pose.Euler;
                euler.z = value;
                if (target != null)
                    target.localEulerAngles = euler;
            }, angle + 360f * direction, duration).SetEase(Ease.Linear).SetTarget(target);
        }

        private Tween ScaleTween(RectTransform target, Pose pose, AnimationCurve curve, float duration, bool open, bool fade)
        {
            float from = open ? 0f : 1f;
            float to = open ? 1f : 0f;
            ApplyScale(target, pose, curve, from, fade);
            return DOVirtual.Float(from, to, duration, value =>
            {
                if (target != null)
                    ApplyScale(target, pose, curve, value, fade);
            }).SetEase(Ease.Linear).SetTarget(target);
        }

        private Tween FlipTween(RectTransform target, Pose pose, AnimationCurve curve, float duration, bool open, bool horizontal)
        {
            float from = open ? 0f : 1f;
            float to = open ? 1f : 0f;
            target.localScale = FlipScale(pose, curve, from, horizontal);
            return DOVirtual.Float(from, to, duration, value =>
            {
                if (target != null)
                    target.localScale = FlipScale(pose, curve, value, horizontal);
            }).SetEase(Ease.Linear).SetTarget(target);
        }

        private void ApplyHidden(RectTransform target, Pose pose, UiMotionType type, float slideDistance, float rotateAngle, AnimationCurve curve, RectTransform movementOrigin, RectTransform movementDestination)
        {
            ApplyRest(target, pose);
            switch (type)
            {
                case UiMotionType.Fade:
                    GetGroup(target).alpha = 0f;
                    break;
                case UiMotionType.Scale:
                    target.localScale = ScaleOf(pose, curve, 0f);
                    break;
                case UiMotionType.FadeScale:
                    ApplyScale(target, pose, curve, 0f, true);
                    break;
                case UiMotionType.Rotate:
                    target.localEulerAngles = pose.Euler + new Vector3(0f, 0f, rotateAngle);
                    break;
                case UiMotionType.FlipHorizontal:
                    target.localScale = FlipScale(pose, curve, 0f, true);
                    break;
                case UiMotionType.FlipVertical:
                    target.localScale = FlipScale(pose, curve, 0f, false);
                    break;
                case UiMotionType.Movement:
                    target.anchoredPosition = MovementPoint(target, movementOrigin, pose.Position);
                    break;
                default:
                    target.anchoredPosition = HiddenPosition(target, pose, type, slideDistance);
                    if (IsFadeSlide(type))
                        GetGroup(target).alpha = 0f;
                    break;
            }
        }

        private void ApplyShown(RectTransform target, Pose pose, UiMotionType type, AnimationCurve curve, RectTransform movementDestination)
        {
            ApplyRest(target, pose);
            switch (type)
            {
                case UiMotionType.Scale:
                    target.localScale = ScaleOf(pose, curve, 1f);
                    break;
                case UiMotionType.FadeScale:
                    target.localScale = ScaleOf(pose, curve, 1f);
                    break;
                case UiMotionType.FlipHorizontal:
                    target.localScale = FlipScale(pose, curve, 1f, true);
                    break;
                case UiMotionType.FlipVertical:
                    target.localScale = FlipScale(pose, curve, 1f, false);
                    break;
                case UiMotionType.Movement:
                    target.anchoredPosition = MovementPoint(target, movementDestination, pose.Position);
                    break;
            }
        }

        private Vector2 MovementPoint(RectTransform target, RectTransform marker, Vector2 fallback)
        {
            if (marker == null || marker == target)
                return fallback;

            RectTransform parent = target.parent as RectTransform;
            if (parent == null)
                return fallback;

            Camera camera = null;
            Canvas canvas = target.GetComponentInParent<Canvas>();
            if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                camera = canvas.worldCamera;

            Vector2 screen = RectTransformUtility.WorldToScreenPoint(camera, marker.position);
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, camera, out Vector2 local))
                return local;

            return fallback;
        }

        private void ApplyScale(RectTransform target, Pose pose, AnimationCurve curve, float normalizedTime, bool fade)
        {
            target.localScale = ScaleOf(pose, curve, normalizedTime);
            if (!fade)
                return;

            CanvasGroup group = GetGroup(target);
            group.alpha = Mathf.Lerp(0f, pose.Alpha, normalizedTime);
        }

        private Vector3 FlipScale(Pose pose, AnimationCurve curve, float normalizedTime, bool horizontal)
        {
            Vector3 scale = pose.Scale;
            float factor = SampleCurve(curve, normalizedTime);
            if (horizontal)
                scale.x *= factor;
            else
                scale.y *= factor;
            return scale;
        }

        private bool IsFadeSlide(UiMotionType type)
        {
            return type == UiMotionType.FadeSlideFromBottom
                || type == UiMotionType.FadeSlideFromTop
                || type == UiMotionType.FadeSlideFromLeft
                || type == UiMotionType.FadeSlideFromRight;
        }

        private Vector3 ScaleOf(Pose pose, AnimationCurve curve, float normalizedTime)
        {
            return pose.Scale * SampleCurve(curve, normalizedTime);
        }

        private float SampleCurve(AnimationCurve curve, float normalizedTime)
        {
            curve = ResolveCurve(curve);
            Keyframe first = curve.keys[0];
            Keyframe last = curve.keys[curve.length - 1];
            float time = Mathf.Lerp(first.time, last.time, Mathf.Clamp01(normalizedTime));
            return curve.Evaluate(time);
        }

        private void ApplyRest(RectTransform target, Pose pose)
        {
            target.anchoredPosition = pose.Position;
            target.localScale = pose.Scale;
            target.localEulerAngles = pose.Euler;
            CanvasGroup group = target.GetComponent<CanvasGroup>();
            if (group == null)
                return;

            group.alpha = pose.Alpha;
            group.interactable = true;
            group.blocksRaycasts = true;
        }

        private Vector2 HiddenPosition(RectTransform target, Pose pose, UiMotionType type, float slideDistance)
        {
            bool horizontal = type == UiMotionType.SlideFromLeft
                || type == UiMotionType.SlideFromRight
                || type == UiMotionType.FadeSlideFromLeft
                || type == UiMotionType.FadeSlideFromRight;
            float distance = slideDistance > 0f
                ? slideDistance
                : Mathf.Max(horizontal ? target.rect.width : target.rect.height, 80f);

            Vector2 offset;
            switch (type)
            {
                case UiMotionType.SlideFromTop:
                case UiMotionType.FadeSlideFromTop:
                    offset = new Vector2(0f, distance);
                    break;
                case UiMotionType.SlideFromLeft:
                case UiMotionType.FadeSlideFromLeft:
                    offset = new Vector2(-distance, 0f);
                    break;
                case UiMotionType.SlideFromRight:
                case UiMotionType.FadeSlideFromRight:
                    offset = new Vector2(distance, 0f);
                    break;
                default:
                    offset = new Vector2(0f, -distance);
                    break;
            }

            return pose.Position + offset;
        }

        private void LockInput(RectTransform target)
        {
            CanvasGroup group = GetGroup(target);
            group.interactable = false;
            group.blocksRaycasts = true;
        }

        private void Unlock(RectTransform target)
        {
            if (target == null)
                return;

            CanvasGroup group = target.GetComponent<CanvasGroup>();
            if (group == null)
                return;

            group.interactable = true;
            group.blocksRaycasts = true;
        }

        private CanvasGroup GetGroup(RectTransform target)
        {
            CanvasGroup group = target.GetComponent<CanvasGroup>();
            if (group == null)
                group = target.gameObject.AddComponent<CanvasGroup>();
            return group;
        }

        private void Kill(RectTransform target)
        {
            DOTween.Kill(target);
            CanvasGroup group = target.GetComponent<CanvasGroup>();
            if (group != null)
                DOTween.Kill(group);
        }

        private AnimationCurve ResolveCurve(AnimationCurve curve)
        {
            if (curve != null && curve.length > 1)
                return curve;
            return AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        }

        private sealed class Pose
        {
            public Vector2 Position;
            public Vector3 Scale;
            public Vector3 Euler;
            public float Alpha;
        }
    }
}
