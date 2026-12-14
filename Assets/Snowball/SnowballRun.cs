using System.Collections.Generic;
using UnityEngine;

namespace Snowball
{
    internal sealed partial class SnowballRun
    {
        public const int SlotCount = 3;
        public const int ShovelSlot = 0;
        public const int MaxHealth = 100;
        private const int MinutesPerDay = 24 * 60;
        private const int StartClock = 20 * 60;
        private const float RoundSeconds = 8f * 60f;
        private const int SecondStageAt = 21 * 60 + 30;
        private const int FinalStageAt = 23 * 60;
        private const int LastNight = 2;
        private const int QuotaIncreasePerNight = 6;
        private const float InteractReach = 2.1f;
        private const float StrikeReach = 1.65f;
        private static readonly Vector3 CarryPosition = new(-0.3f, -0.25f, 0.65f);
        private static readonly int[] TreeStates =
        {
            Animator.StringToHash("Base Layer.Sleep"),
            Animator.StringToHash("Base Layer.WakeUp"),
            Animator.StringToHash("Base Layer.Enrage")
        };

        private enum Result { Running, Won, Midnight, Defeated }

        private sealed class Ornament
        {
            public readonly Transform Item;
            public readonly Transform Socket;
            public readonly string Name;
            public readonly int Points;
            public readonly BoxCollider CollisionBox;
            public readonly GiftBox Gift;
            public readonly MidnightRoom Room;
            private readonly Transform startParent;
            private readonly Vector3 startPosition;
            private readonly Quaternion startRotation;
            private Pose? roundSpawn;
            private readonly Vector3 startScale;
            private readonly Rigidbody body;
            private readonly RigidbodyInterpolation looseInterpolation;
            private readonly TreeOrnamentMount mount;
            private readonly BreakableBauble bauble;
            public bool Hung { get; private set; }
            public bool Stored { get; private set; }
            public bool WasStolen { get; set; }
            private bool pinned;
            private bool removed;
            public bool Lost => removed;
            public bool Unavailable => removed || (Gift != null && Gift.Sealed);
            public bool CanRelocate => Gift == null && Room == null;
            public bool HasRoundSpawn => roundSpawn.HasValue;
            public Transform StartParent => startParent;
            public Pose HomePose => startParent != null
                ? new Pose(startParent.TransformPoint(startPosition), startParent.rotation * startRotation)
                : new Pose(startPosition, startRotation);
            public Collider RadarCollider => body == null || body.detectCollisions ? CollisionBox : null;

            public Ornament(Transform item, Transform socket, System.Action<Vector3> reportShatter)
            {
                Item = item;
                Socket = socket;
                Gift = item.GetComponentInParent<GiftBox>();
                Room = item.GetComponentInParent<MidnightRoom>();
                mount = socket.GetComponent<TreeOrnamentMount>();
                const string prefix = "Ornament - ";
                Name = (item.name.StartsWith(prefix, System.StringComparison.Ordinal)
                    ? item.name.Substring(prefix.Length) : item.name).ToUpperInvariant();
                Points = Name switch
                {
                    "RED STAR" or "FIGURINE" or "MIDNIGHT KEEPSAKE" => 4,
                    "AIRSHIP" or "CLOCKWORK GEAR" or "CLOCK" or "BELL" => 3,
                    "SHORT ICICLE" or "MEDIUM ICICLE" or "LONG ICICLE" or "COAL" => 2,
                    _ => 1
                };
                body = item.GetComponent<Rigidbody>();
                looseInterpolation = body != null ? body.interpolation : RigidbodyInterpolation.None;
                CollisionBox = item.GetComponent<BoxCollider>();
                bauble = item.GetComponent<BreakableBauble>();
                if (bauble != null)
                    bauble.Shattered += point =>
                    {
                        RemoveFromRound();
                        reportShatter(point);
                    };
                startParent = item.parent;
                item.GetLocalPositionAndRotation(out startPosition, out startRotation);
                startScale = item.localScale;
            }

            public void SetRoundSpawn(Pose? pose) => roundSpawn = pose;

            public void DeactivateForCampaign()
            {
                mount?.SetHung(false);
                Item.gameObject.SetActive(false);
            }

            public void Reset(bool pin = false)
            {
                Hung = false;
                Stored = false;
                WasStolen = false;
                pinned = pin || roundSpawn.HasValue;
                removed = false;
                mount?.SetHung(false);
                Place(startParent, startPosition, startRotation);
                if (roundSpawn is Pose spawn)
                    Item.SetPositionAndRotation(spawn.position, spawn.rotation);
                bool sealedGift = Gift != null && Gift.Sealed;
                Item.gameObject.SetActive(!sealedGift);
                if (body != null && Room != null && !Room.Triggered)
                    body.detectCollisions = true;
                else if (!pinned && !sealedGift)
                    SetLoose(Item.position, Item.rotation);
            }

            public void Drop(Vector3 position, Quaternion rotation)
            {
                Stored = false;
                pinned = false;
                Item.SetParent(startParent, false);
                Item.SetPositionAndRotation(position, rotation);
                Item.localScale = startScale;
                Item.gameObject.SetActive(true);
                SetLoose(position, rotation, true);
            }

            private void SetLoose(Vector3 position, Quaternion rotation, bool released = false)
            {
                if (body != null)
                {
                    body.position = position;
                    body.rotation = rotation;
                    body.isKinematic = false;
                    body.detectCollisions = true;
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                    body.interpolation = looseInterpolation;
                    body.WakeUp();
                    bauble?.BeginFall(released);
                }
            }

            public void Hang()
            {
                Hung = true;
                Stored = false;
                Place(Socket, Vector3.zero, Quaternion.identity);
                mount?.SetHung(true);
                Item.gameObject.SetActive(true);
            }

            public void Store(Transform parent, bool visible)
            {
                Stored = true;
                pinned = false;
                Place(parent, CarryPosition, Quaternion.identity);
                Item.gameObject.SetActive(visible);
            }

            public void Take(Transform grip)
            {
                WasStolen = true;
                pinned = false;
                Place(grip, Vector3.zero, Quaternion.identity);
            }

            public void Consume()
            {
                Place(startParent, startPosition, startRotation);
                RemoveFromRound();
            }

            private void RemoveFromRound()
            {
                removed = true;
                pinned = false;
                Item.gameObject.SetActive(false);
            }

            public void UpdateBuried(SnowVolume snow)
            {
                if (pinned && snow.Sample(Item.position) > .14f)
                {
                    pinned = false;
                    SetLoose(Item.position, Item.rotation);
                }
            }

            public void Reveal(SnowVolume snow)
            {
                Vector3 release = Gift.FindReleasePosition(snow, .19f);
                if (snow.Sample(release) >= .19f && !snow.HasFixedObstacle(release, .19f))
                {
                    Drop(release, Item.rotation);
                    return;
                }

                Item.position = release;
                pinned = true;
                Item.gameObject.SetActive(true);
            }

            private void Place(Transform parent, Vector3 position, Quaternion rotation)
            {
                if (body != null)
                {
                    // While attached, the parent transform drives the pose every frame.
                    body.interpolation = RigidbodyInterpolation.None;
                    body.detectCollisions = false;
                    body.isKinematic = true;
                }
                Item.SetParent(parent, false);
                Item.SetLocalPositionAndRotation(position, rotation);
                Item.localScale = startScale;
            }
        }

        private readonly SnowVolume snow;
        private readonly Transform player;
        private readonly Camera view;
        private readonly CharacterController controller;
        private readonly Transform ornamentSocket;
        private Ornament[] ornaments;
        private readonly GiftBox[] gifts;
        private readonly Snowman snowman;
        private readonly Nutcracker nutcracker;
        private readonly RoundLayout layout;
        private readonly Transform[] scatterSites;
        private readonly int firstNightQuota;
        private readonly int availablePoints;
        private Ornament theftTarget;
        private uint treeVoice;
        private Ornament stolenToy;
        private Vector3 roundEntrance;
        private readonly Rigidbody droppedShovel;
        private readonly BoxCollider shovelCollisionBox;
        private readonly RaycastHit[] dropSightHits = new RaycastHit[16];
        private readonly Animator treeAnimator;
        private readonly Collider[] treeColliders;
        internal readonly MidnightAttack Finale;
        internal readonly VictoryScene Victory;
        private readonly CaveInFlurry caveInFlurry;
        private readonly Ornament[] slots = new Ornament[SlotCount + 1];
        private Result result;
        private int currentStage = -1;

        public bool IsOver => result != Result.Running && !Finale.Active;
        internal bool IsCinematic => Finale.Active || Victory.Active;
        internal Vector3? GarlandThreat => result == Result.Running && nutcracker != null && nutcracker.IsAwake
            ? nutcracker.transform.position + Vector3.up * .55f
            : null;
        public bool HasWon => result == Result.Won;
        public bool CanStartNextNight => HasWon && Night < LastNight;
        public bool TreeAttacked => result == Result.Midnight;
        public bool IsDefeated => result == Result.Defeated;
        public int Health { get; private set; }
        internal bool IsPlayerCollider(Collider collider) => collider == controller;
        internal bool CanStealToy => TryGetTheftTarget(out _);
        internal bool HasStolenToy => stolenToy != null;
        public bool IsCarrying => CarriedPoints > 0;
        private int CarriedPoints => (slots[1]?.Points ?? 0) + (slots[2]?.Points ?? 0) + (slots[3]?.Points ?? 0);
        private bool ToySlotsFull => FreeSlot() < 0;
        internal bool QuotaMet => OrnamentPoints >= Quota;
        internal bool CanEndNight => !IsOver && !Finale.Active && QuotaMet && CanReachTree();
        private bool GuideToShovel => !HasShovel && !QuotaMet;
        private bool GuideToTree => ToySlotsFull || OrnamentPoints + CarriedPoints >= Quota;
        public int ActiveSlot { get; private set; }
        public bool ShovelEquipped => ActiveSlot == ShovelSlot && HasShovel;
        public bool HasShovel => !droppedShovel.gameObject.activeSelf;
        public bool CanDropHeldItem => ShovelEquipped || slots[ActiveSlot] != null;
        public string RadarLabel => GuideToShovel ? "SHOVEL" : GuideToTree ? "TREE" : "ORNAMENT";
        public Vector3 TreeTarget => ornamentSocket.position;
        public float Remaining { get; private set; }
        internal int ElapsedSeconds => Mathf.FloorToInt(NightDuration - Remaining);
        private float SecondsPerGameMinute => NightDuration / (MinutesPerDay - StartClock);
        public int ClockMinutes => HasWon ? 0 : (MinutesPerDay - Mathf.CeilToInt(Remaining / SecondsPerGameMinute)) % MinutesPerDay;
        public bool IsNearMidnight => ClockMinutes >= FinalPhaseClock || Remaining <= 0f;
        internal int TreeStage => currentStage;
        internal bool TunnelsBlocked { get; private set; }
        public int Night { get; private set; } = 1;
        public int Quota => Mathf.Clamp(firstNightQuota + (Night - 1) * QuotaIncreasePerNight, 1, availablePoints);
        public int OrnamentPoints { get; private set; }
        internal NightStatistics Statistics { get; private set; }
        internal string NightSummary { get; private set; }

        private int OrnamentsLost
        {
            get
            {
                int count = 0;
                foreach (Ornament ornament in ornaments)
                    if (ornament.Lost)
                        count++;
                return count;
            }
        }

        public SnowballRun(SnowVolume snow, Transform player, Transform ornament, Transform ornamentSocket,
            Transform[] additionalOrnaments, Transform[] additionalSockets, Animator treeAnimator, Transform snowman,
            Transform snowmanSnowball, CharacterController controller, Rigidbody droppedShovel, Nutcracker nutcracker = null,
            GiftBox[] gifts = null, RoundLayout layout = null)
        {
            this.snow = snow;
            this.player = player;
            view = player.GetComponent<Camera>();
            this.controller = controller;
            this.ornamentSocket = ornamentSocket;
            this.treeAnimator = treeAnimator;
            treeColliders = treeAnimator.GetComponentsInChildren<Collider>();
            Finale = new MidnightAttack(view, treeAnimator, snow);
            Victory = new VictoryScene(view, treeAnimator, snow);
            caveInFlurry = new CaveInFlurry(view);
            this.snowman = new Snowman(snowman, snowmanSnowball, controller);
            this.nutcracker = nutcracker;
            this.layout = layout;
            scatterSites = layout?.CopyOrnamentSites() ?? System.Array.Empty<Transform>();
            this.gifts = gifts ?? System.Array.Empty<GiftBox>();
            this.droppedShovel = droppedShovel;
            shovelCollisionBox = droppedShovel.GetComponent<BoxCollider>();
            ornaments = new Ornament[additionalOrnaments.Length + 1];
            ornaments[0] = new Ornament(ornament, ornamentSocket, ReportOrnamentShatter);
            for (int i = 0; i < additionalOrnaments.Length; i++)
                ornaments[i + 1] = new Ornament(additionalOrnaments[i], additionalSockets[i], ReportOrnamentShatter);
            foreach (Ornament item in ornaments)
                availablePoints += item.Points;
            baseOrnaments = ornaments;
            firstNightQuota = layout?.OrnamentPointQuota ?? RoundLayout.DefaultOrnamentPointQuota;
            Reset();
        }

        public void Reset(bool advanceNight = false)
        {
            PrepareNight(advanceNight);
            Finale.Reset();
            Victory.Reset();
            caveInFlurry.Clear();
            Remaining = NightDuration;
            TunnelsBlocked = false;
            result = Result.Running;
            GameAudio.SetMusicCorruption(0f);
            GameAudio.StartMusic();
            roundEntrance = controller.bounds.center;
            System.Array.Clear(slots, 0, slots.Length);
            ActiveSlot = ShovelSlot;
            OrnamentPoints = 0;
            Statistics = new NightStatistics(controller.transform.position.y);
            NightSummary = string.Empty;
            Health = MaxHealth;
            theftTarget = null;
            stolenToy = null;
            droppedShovel.gameObject.SetActive(false);
            foreach (GiftBox gift in gifts)
                gift.ResetGift();
            Transform snowmanSite = AssignRoundSpawns();
            foreach (Ornament item in ornaments)
            {
                item.Room?.ResetRoom();
                item.Reset(nutcracker != null && item.Item == nutcracker.Lure);
            }
            if (layout != null)
            {
                var protectedSites = new List<Vector3>(ornaments.Length + gifts.Length * 2 + 2) { controller.bounds.center };
                foreach (Ornament item in ornaments)
                    protectedSites.Add(item.Item.position);
                foreach (GiftBox gift in gifts)
                {
                    protectedSites.Add(gift.Center);
                    protectedSites.Add(gift.ReleasePosition);
                }
                if (nutcracker != null)
                    protectedSites.Add(nutcracker.HomePosition);
                if (snowmanSite != null)
                    protectedSites.Add(snowmanSite.position);
                if (reinforcementSites != null)
                    foreach (Transform site in reinforcementSites)
                        protectedSites.Add(site.position);
                layout.PlaceSurfaces(snow, controller.bounds.center, protectedSites, Night);
            }
            SetStage(0);
            ResetSnowmen(snowmanSite);
            nutcracker?.ResetEncounter();
            PrepareShelterStart();
        }

        private Transform AssignRoundSpawns()
        {
            Vector3 start = controller.bounds.center;
            layout?.PlaceLocations(snow, start);
            snow.BuildIceFootings();
            if (layout == null)
                return null;
            MineCaves mines = layout.Mines;
            if (mines != null)
                mines.Place(snow, layout.CanUseMineSite);
            layout.PlaceGifts(snow, start, Night > 1);
            Physics.SyncTransforms();
            foreach (Ornament item in ornaments)
                item.SetRoundSpawn(null);

            Transform nutcrackerSite = nutcracker != null ? layout.NextNutcracker(snow) : null;
            if (nutcrackerSite != null)
            {
                nutcracker.SetHome(new Pose(nutcrackerSite.position, nutcrackerSite.rotation));
                Vector3 center = nutcrackerSite.position;
                snow.Carve(center + Vector3.up * .55f, center + Vector3.up * 1.07f, .74f);
                Relocate(nutcracker.Lure, nutcrackerSite.TransformPoint(new Vector3(0f, .72f, .98f)), nutcrackerSite.rotation);
            }

            Transform snowmanSite = layout.NextSnowman();
            if (snowmanSite != null)
            {
                snow.CarveSnowmanDen(snowmanSite);
                Relocate(layout.SnowmanOrnament, snowmanSite.TransformPoint(new Vector3(.74f, .15f, .40f)), snowmanSite.rotation);
            }
            if (Modifier == NightModifier.SnowmanHell)
            {
                reinforcementSites = layout.ExtraSnowmanSites(snowmanSite, 4, roundEntrance);
                foreach (Transform site in reinforcementSites)
                    snow.CarveSnowmanDen(site);
            }

            if (mines != null && mines.CartSocket != null)
                Relocate(mines.CartToy, mines.CartSocket.position, mines.CartSocket.rotation);

            var loose = new List<Ornament>();
            var sites = new List<Pose>();
            foreach (Ornament item in ornaments)
            {
                if (!item.CanRelocate || item.HasRoundSpawn)
                    continue;
                if (layout.FixedOrnamentPose(item.Item) is Pose fixedPose)
                {
                    item.SetRoundSpawn(fixedPose);
                    continue;
                }
                loose.Add(item);
                if (layout.IsInLocation(item.StartParent))
                    sites.Add(item.HomePose);
            }

            var eligible = new List<Transform>(scatterSites.Length);
            foreach (Transform site in scatterSites)
                if (layout.CanScatter(site.position) && !snow.HasFixedObstacle(site.position, .30f))
                    eligible.Add(site);
            int outsideCount = Mathf.Min(loose.Count - sites.Count, eligible.Count);
            for (int i = 0; i < outsideCount; i++)
            {
                int choice = Random.Range(i, eligible.Count);
                (eligible[i], eligible[choice]) = (eligible[choice], eligible[i]);
                Transform site = eligible[i];
                sites.Add(new Pose(site.position, site.rotation * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f)));
            }

            for (int i = 0; i < loose.Count; i++)
            {
                int choice = Random.Range(i, loose.Count);
                (loose[i], loose[choice]) = (loose[choice], loose[i]);
            }
            loose.Sort((a, b) => a.Points.CompareTo(b.Points));
            sites.Sort((a, b) => (a.position - start).sqrMagnitude.CompareTo((b.position - start).sqrMagnitude));
            for (int i = 0; i < sites.Count; i++)
                loose[i].SetRoundSpawn(sites[i]);
            return snowmanSite;
        }

        private void Relocate(Transform target, Vector3 position, Quaternion rotation)
        {
            foreach (Ornament item in ornaments)
            {
                if (item.Item != target || !item.CanRelocate)
                    continue;

                item.SetRoundSpawn(new Pose(position, rotation));
                return;
            }
        }

        public void Tick(float delta)
        {
            if (Finale.Active)
            {
                Finale.Tick(delta);
                return;
            }
            if (IsOver)
                return;

            caveInFlurry.Tick(delta);
            Bounds playerBounds = controller.bounds;
            if (snow.InsideGlobe(playerBounds.center, 0f))
                Statistics.Explore(layout, controller.transform.position, playerBounds.center);
            Remaining = Mathf.Max(0f, Remaining - delta);
            GameAudio.SetMusicCorruption(100f * (1f - Remaining / NightDuration));
            if (Remaining == 0f)
            {
                FinishNight(Result.Midnight);
                return;
            }

            int clock = ClockMinutes;
            int stage = clock >= FinalPhaseClock ? 2 : clock >= SecondPhaseClock ? 1 : 0;
            bool finalPhaseStarted = stage == 2 && currentStage != 2;
            SetStage(stage);
            if (finalPhaseStarted)
            {
                caveInFlurry.Begin();
                foreach (Snowman enemy in snowmen)
                    enemy.Enrage();
                CollapseTreeApproaches(playerBounds.center);
            }

            if (Modifier == NightModifier.Freeze && stage >= 1)
                snow.FreezeRemainingSnow(1f - Remaining / ((MinutesPerDay - SecondPhaseClock) * SecondsPerGameMinute));
            snowmanPack.Tick(delta);
            foreach (Snowman enemy in snowmen)
            {
                TickSnowman(enemy, delta);
                if (IsOver)
                    return;
            }
            foreach (Ornament item in ornaments)
                item.UpdateBuried(snow);
            foreach (GiftBox gift in gifts)
                if (gift.Tick(delta))
                    foreach (Ornament item in ornaments)
                        if (item.Gift == gift)
                            item.Reveal(snow);
            nutcracker?.Tick(snow, controller.bounds, this, delta);
            GameAudio.SetChase(nutcracker != null && nutcracker.IsChasing);
        }

        private void TickSnowman(Snowman enemy, float delta)
        {
            bool ballWasFlying = enemy.BallInFlight;
            Collider snowballHit = enemy.Tick(snow, delta);
            if (snowballHit == controller)
            {
                GameAudio.Play(SoundCue.SnowballHit, player.gameObject);
                enemy.Laugh();
                if (!TryAbsorbHitWithBucket())
                {
                    DropHeldItem();
                    ApplyDamage(5);
                }
            }
            else if (snowballHit != null && nutcracker != null &&
                snowballHit.GetComponentInParent<Nutcracker>() == nutcracker)
            {
                if (nutcracker.TryStun())
                {
                    GameAudio.Play(SoundCue.SnowballHit, nutcracker.gameObject);
                    Statistics.SnowballStuns++;
                    Statistics.TrackChase(0f, false);
                    theftTarget = null;
                    DropStolenToy();
                }
            }
            else if (ballWasFlying && !enemy.BallInFlight)
                Statistics.SnowballsAvoided++;
        }

        private void FinishNight(Result outcome)
        {
            caveInFlurry.Clear();
            result = outcome;
            if (CanStartNextNight)
                upcomingModifier = (NightModifier)Random.Range(1, 4);
            int mines = layout?.Mines?.ActiveCount ?? 0;
            NightSummary = Statistics.Build(ElapsedSeconds, Mathf.CeilToInt(Remaining), HasWon, OrnamentsLost,
                (layout?.BuildingCount ?? 0) + mines, mines);
            if (HasWon)
            {
                GameAudio.Stop(treeVoice);
                treeVoice = 0;
                currentStage = -1;
                Victory.Begin();
                GameAudio.StopMusic();
                GameAudio.Play(SoundCue.StingerWin, player.gameObject);
            }
            else if (result == Result.Midnight)
            {
                SetStage(2);
                if (Modifier == NightModifier.Freeze)
                    snow.FreezeRemainingSnow(1f);
                Finale.Begin();
                GameAudio.StopMusic();
            }
            foreach (Snowman enemy in snowmen)
                enemy.StopBall();
            nutcracker?.Stop();
        }

        internal void DisposeFlurry() => caveInFlurry.Dispose();

        private void CollapseTreeApproaches(Vector3 playerCenter)
        {
            var protectedPoints = new List<Vector3> { playerCenter, TreeTarget };
            foreach (Snowman enemy in snowmen)
                protectedPoints.Add(enemy.Position);
            if (nutcracker != null)
                protectedPoints.Add(nutcracker.transform.position + Vector3.up * .7f);
            if (!HasShovel)
                protectedPoints.Add(droppedShovel.worldCenterOfMass);
            foreach (Ornament item in ornaments)
                if (!item.Hung && !item.Stored && !item.Unavailable)
                    protectedPoints.Add(item.Item.position);
            foreach (GiftBox gift in gifts)
                if (gift.Sealed)
                    protectedPoints.Add(gift.Center);
            TunnelsBlocked = snow.CollapseApproaches(roundEntrance, playerCenter, protectedPoints) > 0;
        }

        internal void TryEndNight()
        {
            if (CanEndNight)
                FinishNight(Result.Won);
        }

        internal void ReportPlayerDig(Vector3 feet, bool quiet, SnowSurface surface, bool cutSnow)
        {
            if (result != Result.Running)
                return;

            if (cutSnow)
                Statistics.Digs++;
            nutcracker?.HearDig(snow, feet, quiet, surface);
            foreach (Snowman enemy in snowmen)
                enemy.HearDig(snow, feet, quiet);
        }

        internal void ReportPlayerFootstep(Vector3 feet)
        {
            if (result == Result.Running)
                nutcracker?.HearFootstep(snow, feet);
        }

        private void ReportOrnamentShatter(Vector3 impact)
        {
            if (result == Result.Running)
                nutcracker?.HearOrnamentShatter(snow, impact);
        }

        private void ApplyDamage(int damage)
        {
            Health = Mathf.Max(0, Health - damage);
            if (Health == 0)
                FinishNight(Result.Defeated);
        }

        internal bool ReceiveNutcrackerHit()
        {
            if (TryAbsorbHitWithBucket())
                return false;

            theftTarget = slots[ActiveSlot];
            for (int i = ShovelSlot + 1; i < InventorySlots; i++)
            {
                Ornament toy = slots[i];
                if (toy == null)
                    continue;

                theftTarget ??= toy;
                Pose drop = ImpactDropPose(toy.CollisionBox, false, i * 2);
                toy.Drop(drop.position, drop.rotation);
                PlayOrnamentDrop(drop.position);
                slots[i] = null;
                Physics.SyncTransforms();
            }
            if (HasShovel)
                DropShovel(ImpactDropPose(shovelCollisionBox, true, 0));
            ApplyDamage(Random.Range(30, 41));
            return true;
        }

        internal bool TryGetTheftTarget(out Vector3 position)
        {
            position = default;
            if (theftTarget == null || theftTarget.Hung || theftTarget.Stored || theftTarget.Unavailable)
                return false;
            position = theftTarget.Item.position;
            return true;
        }

        internal void StealToy(Transform grip)
        {
            if (!TryGetTheftTarget(out _))
                return;
            stolenToy = theftTarget;
            theftTarget = null;
            stolenToy.Take(grip);
        }

        internal void ConsumeStolenToy()
        {
            stolenToy?.Consume();
            stolenToy = null;
        }

        internal void DropStolenToy()
        {
            if (stolenToy == null)
                return;
            Transform item = stolenToy.Item;
            stolenToy.Drop(item.position, item.rotation);
            PlayOrnamentDrop(item.position);
            stolenToy = null;
        }

        public void DropHeldItem()
        {
            if (IsOver || !CanDropHeldItem)
                return;

            Ornament held = slots[ActiveSlot];
            BoxCollider box = held == null ? shovelCollisionBox : held.CollisionBox;
            if (box == null || !TryFindDropPose(box, held == null, out Pose drop))
                return;

            if (held != null)
            {
                held.Drop(drop.position, drop.rotation);
                PlayOrnamentDrop(drop.position);
                slots[ActiveSlot] = null;
                return;
            }

            DropShovel(drop);
        }

        private void PlayOrnamentDrop(Vector3 position)
        {
            bool onSnow = false;
            float nearest = float.PositiveInfinity;
            foreach (RaycastHit hit in Physics.RaycastAll(position + Vector3.up * .3f, Vector3.down, 2.5f,
                         Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.attachedRigidbody != null || hit.collider == controller || hit.distance >= nearest)
                    continue;
                nearest = hit.distance;
                onSnow = snow.OwnsCollider(hit.collider);
            }
            GameAudio.PlaySurfaceAt(SoundCue.OrnamentDrop, position, onSnow);
        }

        private void DropShovel(Pose drop)
        {
            droppedShovel.transform.SetPositionAndRotation(drop.position, drop.rotation);
            droppedShovel.gameObject.SetActive(true);
            droppedShovel.position = drop.position;
            droppedShovel.rotation = drop.rotation;
            droppedShovel.linearVelocity = Vector3.zero;
            droppedShovel.angularVelocity = Vector3.zero;
            droppedShovel.WakeUp();
            GameAudio.Play(SoundCue.ShovelDrop, droppedShovel.gameObject);
        }

        public bool CanStrikeSnowman(Ray ray)
        {
            strikeTarget = null;
            if (IsOver || !ShovelEquipped)
                return false;
            float nearest = StrikeReach;
            foreach (Snowman enemy in snowmen)
                if (enemy.TryFindStrike(ray, nearest, out RaycastHit hit) &&
                    !snow.FindObstruction(ray.origin, ray.direction, hit.distance, 0f, out _) &&
                    !IsPathBlocked(ray.origin, ray.direction * hit.distance))
                {
                    nearest = hit.distance;
                    strikeTarget = enemy;
                }
            return strikeTarget != null;
        }

        public void StrikeSnowman()
        {
            if ((strikeTarget ?? snowman).Strike(snow, player.position))
                Statistics.SnowmanHits++;
        }

        public void RemoveBucket()
        {
            if (!IsOver && snowman.Rig != null && snowman.Rig.BucketWorn)
                snowman.Rig.DropBucket(ImpactDropPose(snowman.Rig.BucketCollider, false, 0));
        }

        private bool TryAbsorbHitWithBucket()
        {
            SnowmanRig rig = snowman.Rig;
            if (rig == null || !rig.BucketWorn)
                return false;

            rig.BreakWornBucket(ImpactDropPose(rig.BucketCollider, false, 0));
            Statistics.BucketSaves++;
            return true;
        }

        private bool CanWearBucket() => view != null && snowman.Rig != null && snowman.Rig.BucketOnGround &&
            CanReach(snowman.Rig.BucketCollider.bounds.center, .20f, snowman.Rig.BucketCollider.transform, snowman.Rig.BucketCollider);

        private Pose ImpactDropPose(BoxCollider box, bool isShovel, int directionIndex)
        {
            if (box != null && TryFindDropPose(box, isShovel, out Pose pose, directionIndex))
                return pose;

            Quaternion rotation = Quaternion.Euler(0f, player.eulerAngles.y + directionIndex * 45f, 0f);
            Vector3 center = controller.bounds.center + Vector3.up * .15f;
            Vector3 edge = center + rotation * Vector3.forward * .27f;
            if (snow.Sample(edge) > .10f)
                center = edge;
            Vector3 colliderOffset = box == null ? Vector3.zero : Vector3.Scale(box.center, box.transform.lossyScale);
            return new Pose(center - rotation * colliderOffset, rotation);
        }

        private bool TryFindDropPose(BoxCollider box, bool isShovel, out Pose pose, int directionIndex = 0)
        {
            const float floorBelowFeet = .45f;
            const float dropAboveFloor = .08f;
            Bounds playerBounds = controller.bounds;
            float yaw = player.eulerAngles.y;
            Vector3 scale = box.transform.lossyScale;
            Vector3 halfSize = Vector3.Scale(box.size, scale) * .5f;
            float probeDepth = playerBounds.extents.y + floorBelowFeet - halfSize.y;
            for (int i = 0; i < 16; i++)
            {
                Quaternion side = Quaternion.Euler(0f, yaw + (i + directionIndex) % 8 * 45f, 0f);
                Vector3 direction = side * Vector3.forward;
                Quaternion rotation = isShovel ? side * Quaternion.Euler(0f, 90f, 0f) : side;
                float radius = i < 8 ? .62f : .95f;
                Vector3 start = playerBounds.center + direction * radius;
                if (Physics.CheckBox(start, halfSize, rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    || !Physics.BoxCast(start, halfSize, Vector3.down, out RaycastHit floor, rotation,
                        probeDepth, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    || floor.normal.y < .75f || floor.collider.attachedRigidbody != null)
                    continue;

                Vector3 center = start + Vector3.down * Mathf.Max(0f, floor.distance - dropAboveFloor);
                Vector3 offset = center - player.position;
                if (offset.sqrMagnitude > InteractReach * InteractReach
                    || snow.FindObstruction(player.position, offset.normalized, offset.magnitude, 0f, out _)
                    || IsPathBlocked(player.position, offset))
                    continue;

                pose = new Pose(center - rotation * Vector3.Scale(box.center, scale), rotation);
                return true;
            }

            pose = default;
            return false;
        }

        private bool IsPathBlocked(Vector3 origin, Vector3 offset, Transform target = null)
        {
            int count = Physics.RaycastNonAlloc(origin, offset.normalized, dropSightHits, offset.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (dropSightHits[i].collider != controller &&
                    (target == null || !dropSightHits[i].transform.IsChildOf(target)))
                    return true;
            return false;
        }

        public void Interact()
        {
            if (IsOver)
                return;

            if (IsCarrying && CanReachTree())
            {
                int slot = DecorationSlot();
                Ornament toy = slots[slot];
                toy.Hang();
                GameAudio.Play(toy.Name == "RED STAR" ? SoundCue.StarPlace : SoundCue.OrnamentHang, toy.Socket.gameObject);
                slots[slot] = null;
                bool quotaWasMet = QuotaMet;
                OrnamentPoints += toy.Points;
                if (!quotaWasMet && QuotaMet)
                    GameAudio.Play(SoundCue.QuotaComplete, player.gameObject);
                if (ActiveSlot == slot)
                    SelectSlot(ShovelSlot);
                return;
            }
            if (!HasShovel && CanReach(droppedShovel.worldCenterOfMass, .43f, droppedShovel.transform, shovelCollisionBox))
            {
                droppedShovel.gameObject.SetActive(false);
                GameAudio.Play(SoundCue.ShovelPickup, player.gameObject);
                SelectSlot(ShovelSlot);
                return;
            }

            if (CanWearBucket())
            {
                snowman.Rig.WearBucket(view);
                return;
            }

            GiftBox gift = FindReachableGift();
            if (gift != null)
            {
                gift.BeginOpen(player);
                Statistics.GiftsOpened++;
                return;
            }

            int free = FreeSlot();
            if (free < 0)
                return;

            Ornament pickedUp = FindReachableOrnament();
            if (pickedUp == null)
                return;

            slots[free] = pickedUp;
            if (pickedUp.WasStolen)
            {
                Statistics.OrnamentsRecovered++;
                pickedUp.WasStolen = false;
            }
            if (pickedUp == stolenToy)
                stolenToy = null;
            if (pickedUp == theftTarget)
                theftTarget = null;
            pickedUp.Store(player, ActiveSlot == free);
            GameAudio.Play(SoundCue.OrnamentPickup, player.gameObject);
            pickedUp.Room?.TakeKeepsake();
        }

        public void SelectSlot(int slot)
        {
            if (IsOver || (uint)slot >= InventorySlots || slot == ActiveSlot)
                return;

            slots[ActiveSlot]?.Item.gameObject.SetActive(false);
            ActiveSlot = slot;
            slots[ActiveSlot]?.Item.gameObject.SetActive(true);
        }

        public string SlotName(int slot) => slot == ShovelSlot && HasShovel ? "SHOVEL" : slots[slot]?.Name ?? string.Empty;
        public int SlotPoints(int slot) => slots[slot]?.Points ?? 0;

        private int DecorationSlot() => slots[ActiveSlot] != null ? ActiveSlot :
            System.Array.FindIndex(slots, ShovelSlot + 1, item => item != null);

        private int FreeSlot() => ActiveSlot != ShovelSlot && slots[ActiveSlot] == null
            ? ActiveSlot : System.Array.IndexOf(slots, null, ShovelSlot + 1, InventorySlots - 1);

        public bool TryGetRadarReading(out Vector3 offset, out float distance)
        {
            offset = default;
            distance = 0f;
            if (IsOver)
                return false;

            Bounds playerBounds = controller.bounds;
            if (GuideToShovel)
            {
                distance = MeasureRadarDistance(playerBounds, droppedShovel.worldCenterOfMass,
                    shovelCollisionBox, out offset);
                return true;
            }
            if (GuideToTree)
            {
                distance = MeasureRadarDistance(playerBounds, TreeTarget, null, out offset);
                return true;
            }

            distance = float.PositiveInfinity;
            foreach (Ornament item in ornaments)
            {
                if (item.Hung || item.Stored || item.Unavailable)
                    continue;

                BoxCollider box = item.CollisionBox;
                Vector3 target = box != null ? box.transform.TransformPoint(box.center) : item.Item.position;
                float candidate = MeasureRadarDistance(playerBounds, target, item.RadarCollider, out Vector3 bearing);
                if (candidate < distance)
                {
                    distance = candidate;
                    offset = bearing;
                }
            }
            foreach (GiftBox gift in gifts)
            {
                if (!gift.CanOpen)
                    continue;

                float candidate = MeasureRadarDistance(playerBounds, gift.Center, gift.Shell, out Vector3 bearing);
                if (candidate < distance)
                {
                    distance = candidate;
                    offset = bearing;
                }
            }
            return !float.IsPositiveInfinity(distance);
        }

        private static float MeasureRadarDistance(Bounds player, Vector3 target, Collider targetCollider, out Vector3 offset)
        {
            float radius = Mathf.Min(player.extents.x, player.extents.z);
            float axisBottom = player.min.y + radius;
            float axisTop = player.max.y - radius;
            Vector3 axisPoint = player.center;
            axisPoint.y = Mathf.Clamp(target.y, axisBottom, axisTop);
            Vector3 nearest = targetCollider != null ? targetCollider.ClosestPoint(axisPoint) : target;
            axisPoint.y = Mathf.Clamp(nearest.y, axisBottom, axisTop);

            offset = target - player.center;
            offset.y = nearest.y - Mathf.Clamp(nearest.y, player.min.y, player.max.y);
            return Mathf.Max(0f, Vector3.Distance(axisPoint, nearest) - radius);
        }

        public string ActionHint
        {
            get
            {
                if (IsOver)
                    return string.Empty;
                if ((QuotaMet || IsCarrying) && CanReachTree())
                {
                    string decorate = IsCarrying ? $"E   DECORATE +{slots[DecorationSlot()].Points}" : string.Empty;
                    if (!QuotaMet)
                        return decorate;
                    return IsCarrying ? decorate + "   /   HOLD E   END NIGHT" : "HOLD E   END NIGHT";
                }
                if (!HasShovel && CanReach(droppedShovel.worldCenterOfMass, .43f, droppedShovel.transform, shovelCollisionBox))
                    return "E   PICK UP SHOVEL";
                if (CanWearBucket())
                    return "E   WEAR BUCKET / B   REMOVE";
                if (FindReachableGift() != null)
                    return "E   OPEN GIFT";
                Ornament target = FindReachableOrnament();
                if (target == null)
                    return string.Empty;
                if (FreeSlot() < 0)
                    return $"INVENTORY FULL   /   {target.Points} PTS";
                return target == stolenToy ? $"E   TAKE BACK   {target.Points} PTS" : $"E   PICK UP   {target.Points} PTS";
            }
        }

        private GiftBox FindReachableGift()
        {
            foreach (GiftBox gift in gifts)
                if (gift.CanOpen && CanReach(gift.Center, .33f, gift.transform, gift.Shell))
                    return gift;
            return null;
        }

        private Ornament FindReachableOrnament()
        {
            Ornament best = null;
            float closestAim = float.PositiveInfinity;
            foreach (Ornament item in ornaments)
            {
                if (item.Hung || item.Stored || item.Unavailable)
                    continue;

                if (item.Room != null && !item.Room.Triggered &&
                    !item.Room.CanCollect(controller.bounds.center - Vector3.up * controller.bounds.extents.y))
                    continue;

                Vector3 offset = item.Item.position - player.position;
                float alignment = Vector3.Dot(offset.normalized, player.forward);
                if (1f - alignment < closestAim && CanReach(item.Item.position, .3f, item.Item, item.RadarCollider as BoxCollider))
                {
                    closestAim = 1f - alignment;
                    best = item;
                }
            }
            return best;
        }

        private bool CanReachTree()
        {
            Transform tree = treeAnimator.transform;
            Ray aim = new(player.position, player.forward);
            foreach (Collider collider in treeColliders)
            {
                if (!collider.enabled || collider.isTrigger || !collider.gameObject.activeInHierarchy)
                    continue;

                if (collider.Raycast(aim, out RaycastHit hit, InteractReach)
                    && HasReachPath(aim.direction, hit.distance, tree))
                    return true;
            }

            return CanReach(TreeTarget, .65f, tree);
        }

        private bool CanReach(Vector3 target, float aimRadius, Transform targetObject, BoxCollider targetBox = null)
        {
            Vector3 eye = player.position;
            bool useBox = targetBox != null && targetBox.enabled && targetBox.gameObject.activeInHierarchy;
            if (useBox && targetBox.Raycast(new Ray(eye, player.forward), out RaycastHit aimed, InteractReach))
                return HasReachPath(player.forward, aimed.distance, targetObject);

            Vector3 offset = (useBox ? targetBox.bounds.center : target) - eye;
            float along = Vector3.Dot(offset, player.forward);
            if (along < 0f || (offset - player.forward * along).sqrMagnitude > aimRadius * aimRadius)
                return false;

            float distance = offset.magnitude;
            Vector3 direction = offset.normalized;
            if (useBox && targetBox.Raycast(new Ray(eye, direction), out RaycastHit face, distance))
                distance = face.distance;

            return distance <= InteractReach && HasReachPath(direction, distance, targetObject);
        }

        private bool HasReachPath(Vector3 direction, float distance, Transform targetObject)
        {
            return !IsPathBlocked(player.position, direction * distance, targetObject)
                && !snow.HitsIce(player.position, direction, distance)
                && !snow.FindObstruction(player.position, direction, distance, 0f, out _);
        }

        private void SetStage(int index)
        {
            if (currentStage == index)
                return;

            treeAnimator.Play(TreeStates[index], 0, 0f);
            GameAudio.Stop(treeVoice);
            treeVoice = GameAudio.Play(index switch
            {
                0 => SoundCue.TreeSnore,
                1 => SoundCue.TreeWake,
                _ => SoundCue.TreeEnrage
            }, treeAnimator.gameObject);
            currentStage = index;
        }
    }
}
