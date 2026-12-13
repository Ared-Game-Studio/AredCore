using System;

namespace Ared.Core.Internal
{
    public static class AnalyticsManager
    {
        [Obsolete("Use InitializeAll instead.")]
        public static void InitializeGameAnalyticsAndFacebook()
        {
            InitializeAll();
        }

        // Initialize both Game Analytics and Facebook Analytics
        public static void InitializeAll()
        {
            InitializeGameAnalytics();
            InitializeFacebookAnalytics();
        }

        public static void InitializeGameAnalytics()
        {
            // Initialize Game Analytics
            var gameAnalyticsHandler = new GameAnalyticHandler();
        }

        public static void InitializeFacebookAnalytics()
        {
            // Initialize Facebook Analytics
            var facebookHandler = new FacebookAnalyticHandler();
        }
    }
}
