using UnityEngine;

namespace UI.Motion
{
    public enum UiMotionType
    {
        Fade,
        [InspectorName("Slide From Bottom")]
        SlideFromBottom,
        [InspectorName("Slide From Top")]
        SlideFromTop,
        [InspectorName("Slide From Left")]
        SlideFromLeft,
        [InspectorName("Slide From Right")]
        SlideFromRight,
        Scale,
        [InspectorName("Fade + Slide From Bottom")]
        FadeSlideFromBottom,
        [InspectorName("Fade + Slide From Top")]
        FadeSlideFromTop,
        [InspectorName("Fade + Slide From Left")]
        FadeSlideFromLeft,
        [InspectorName("Fade + Slide From Right")]
        FadeSlideFromRight,
        [InspectorName("Fade + Scale")]
        FadeScale,
        Rotate,
        [InspectorName("Flip Horizontal")]
        FlipHorizontal,
        [InspectorName("Flip Vertical")]
        FlipVertical,
        Movement
    }
}
