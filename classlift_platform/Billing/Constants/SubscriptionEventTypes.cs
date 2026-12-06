namespace Billing.Constants
{
    public static class SubscriptionEventTypes
    {
        public const string Created = "Created";

        public const string TrialStarted = "TrialStarted";

        public const string TrialEnded = "TrialEnded";

        public const string PlanChanged = "PlanChanged";

        public const string Suspended = "Suspended";

        public const string Cancelled = "Cancelled";

        public const string PaymentReceived = "PaymentReceived";

        public const string PaymentFailed = "PaymentFailed";

        public const string CancellationRequested = "CancellationRequested";
    }
}
