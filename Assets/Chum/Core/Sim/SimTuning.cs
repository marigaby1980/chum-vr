namespace Chum.Core
{
    /// <summary>Server-only numbers: how the animals behave and how strict the rules are. What players feel directly is in Contracts/Tuning.cs.</summary>
    public static class SimTuning
    {
        // Commands
        public const float ReachSlack = 0.6f;           // latency allowance on top of every reach check
        public const float SwingInterval = 0.2f;        // fastest useful swing per hand
        public const float PullInterval = 0.3f;
        public const float StrokeInterval = 0.22f;
        public const int MaxCommandsPerSecond = 90;     // more than hands can do; the rest is dropped
        public const float ThrowSpeedMax = 22f;         // m/s

        // Body
        public const float BodyBelowHead = 0.36f;       // head to the middle of the body
        public const float WadeBelowHead = 0.48f;       // when this point is under water the player counts as in it
        public const float BleedPerBite = 0.35f, BleedPerLimb = 1.0f, BleedMax = 3.5f, ClotPerSecond = 0.02f;
        public const float BreathSeconds = 14f, DrownPerSecond = 9f;

        // The hunt
        public const float HearSplash = 45f, SmellBlood = 90f;
        public const float LoseInterest = 12f;          // seconds circling food that got out of reach
        public const float BaitRange = 28f;             // bait this close to a swimmer draws the pack off
        public const float BucketSeconds = 14f, MeatSeconds = 6f;
        public const float BloodCloudFactor = 0.75f;    // window multiplier inside somebody else's blood
        public const int PartyMin = 3, PartyMax = 6;    // Ripjaws working one swimmer
        public const float ArriveSpeedMax = 15f;        // a late animal may hurry this much while it is still far off in the dark

        // Leviathan
        public const float LeviathanEvery = 600f;       // seconds of somebody being out at sea between visits
        public const float LeviathanStays = 170f;

        // World
        public const int MaxItems = 260;
        public const float ItemLifetime = 900f;
        public const float CarcassLifetime = 300f;
        public const int MaxFlotsam = 7;
        public const float DayShareOfHour = 51.43f, NightShareOfHour = 36f; // real seconds per game hour, so that night is a third of the day
    }
}
