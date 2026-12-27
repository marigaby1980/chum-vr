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
        public const float AttackFrom = 20f;            // no attack run starts further out than this
        public const float RingSeconds = 1.7f;          // how long the pack should have been circling when the clock runs out
        public const float BiteSpacing = 0.45f;         // two sets of teeth never close on the same swimmer faster than this
        public const float MeterNoticed = 0.15f, MeterClosing = 0.6f; // where the phases change
        public const float MeterMax = 1.5f;
        public const float WadeRecover = 0.5f;          // shallows wind the meter down at this share of the dry rate
        public const float HopSeconds = 1.4f;           // a breach jump this short does not count as getting out
        public const float HopReach = 1.0f;             // jaws still reach a body this far above the water
        public const float Unseen = 24f;                // nothing may appear closer to anybody than this
        public const float BloodRadius = 6f;
        public const float ReinforceSeconds = 7f;       // before a fresh animal replaces one that was killed out of a pack at work
        public const float MournSeconds = 10f;          // the pack fighting over what is left of somebody
        public const int FeastFish = 4;                 // how many Ripjaws tear at a body in the sea, more when more were hunting
        public const float FeastReach = 28f;            // any this near comes to it; if too few do, more come out of the gloom
        public const float TearBy = 4.2f;               // by now, counted from the death, the body is in pieces whatever happens
        public const float HalveChance = 0.65f;         // how often the sea rips a body in two rather than taking it apart piece by piece
        public const float VoiceShore = 12f, VoiceEarshot = 45f;

        // Animals in general
        public const int RipjawsBase = 6, RipjawsPerPlayer = 2, PackMax = 8; // packs of 5 to 9 once they have been shared out
        public const int PlayersPerHookmaw = 2, HookmawsMax = 3;
        public const float PatrolDistance = 55f;        // how far from the nearest player packs like to wander
        public const float ForgetDistance = 230f;       // further away than this from everybody they are moved closer
        public const float RespawnSeconds = 35f;        // before a killed Ripjaw is replaced
        public const float HookmawRespawnSeconds = 240f;
        public const float NibbleEvery = 4.5f;          // seconds between frustrated bites at a raft, per pack
        public const float SpikeDamage = 35f;           // what a spike ram does to whatever bites that side

        // Hookmaw
        public const float ShakesToFree = 9f, ShakeInterval = 0.15f; // full-strength shakes, and the fastest they count
        public const float HurtToFree = 70f;            // damage friends must do while it holds somebody
        public const int RaidBites = 3;                 // attacks on a raft before it loses interest
        public const float RaidPause = 100f, RaidEvery = 11f;
        public const float SnatchEdge = 1.25f;          // standing this close to an open edge invites it to jump

        // Leviathan attacks
        public const float CoilSeconds = 6f, HurtToUncoil = 260f;

        // Leviathan
        public const float LeviathanEvery = 600f;       // seconds of somebody being out at sea between visits
        public const float LeviathanStays = 170f;
        public const float LeviathanShows = 11;           // seconds it goes round its prey in plain sight before it strikes
        public const float LeviathanSearches = 10;       // seconds it goes on looking when nobody is in reach
        public const float LeviathanAfterKill = 1500f;  // extra seconds of peace after it has been killed
        public const float LeviathanHeals = 0.1f;       // share of its health it gets back between visits
        public const float AtSeaRadius = 175f;          // out here counts as being at sea

        // Things thrown, dropped and blown up
        public const float ThrowFullSpeed = 12f;        // m/s at which a throw does the damage in the item table
        public const float EmbedSpeed = 4.5f;           // points stick when they arrive at least this fast
        public const float BlastRadius = 4f, BlastCore = 1f; // full damage inside the core, none at the edge
        public const float BlastOnWood = 0.8f;          // share of it that cells and structures take
        public const float BoltSpeed = 46f, BoltGravity = 0.3f;

        // Ropes
        public const float RopeLength = 30f;            // metres on a harpoon, grapple or ballista bolt
        public const float RopeStretch = 3.2f;          // metres past its set length at which it snaps
        public const float RopePull = 900f;             // newtons per metre of stretch
        public const float ReelPerSecond = 6f;

        // Work
        public const float SwingFull = 4f, SwingLeast = 1f; // m/s for normal damage, and what counts as a swing at all
        public const float FistDamage = 3f;
        public const float ClumsyButcher = 0.35f;       // cutting up a carcass with something that is merely sharp
        public const float RepairPerWood = 0.15f, RepairPerIngot = 0.4f;
        public const float FuelMax = 600f;              // seconds of fire one hearth holds
        public const float BenchReach = 3f;
        public const float SipShare = 0.25f, SipWater = 25f; // one drink from a rain catcher
        public const float StrokeMax = 90f, HandStrokeMax = 32f; // newton seconds from a paddle, and from a bare hand
        public const float PalmPickBelowCrown = 3.2f;   // how near the top of a palm a hand must be to reach the nuts

        // Weather
        public const float CalmMin = 240f, CalmMax = 480f, StormMin = 80f, StormMax = 180f, StormRise = 45f, FirstStorm = 420f;
        public const float FlotsamMin = 35f, FlotsamMax = 60f;
        public const float CatcherFillStorm = 75f, CatcherFillDew = 900f; // seconds to fill a rain catcher

        // World
        public const int MaxItems = 260;
        public const float ItemLifetime = 900f;
        public const float CarcassLifetime = 300f;
        public const int MaxFlotsam = 7;
        public const float DayShareOfHour = 51.43f, NightShareOfHour = 36f; // real seconds per game hour, so that night is a third of the day
    }
}
