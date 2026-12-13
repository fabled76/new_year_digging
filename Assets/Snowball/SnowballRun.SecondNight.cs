using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;
using Object = UnityEngine.Object;

namespace Snowball
{
    internal sealed partial class SnowballRun
    {
        private readonly SnowmanPack snowmanPack = new();
        private readonly List<Snowman> snowmen = new(5);
        private readonly List<Snowman> reinforcements = new(4);
        private List<Transform> reinforcementSites;
        private readonly List<Vector3> shelterRoute = new();
        private Ornament[] baseOrnaments;
        private Ornament[] bonusOrnaments;
        private Ornament[] secondNightOrnaments;
        private Snowman strikeTarget;
        private NightModifier upcomingModifier;

        internal NightModifier Modifier { get; private set; }
        internal NightModifier UpcomingModifier => upcomingModifier;
        internal NightReward SelectedReward { get; private set; }
        internal NightReward Reward { get; private set; }
        internal int Surplus => Mathf.Max(0, OrnamentPoints - Quota);
        internal int InventorySlots => SlotCount + (Reward == NightReward.Backpack ? 1 : 0);
        internal float NightDuration => RoundSeconds + (Reward == NightReward.ExtraTime ? 30f : 0f);
        internal int SecondPhaseClock => SecondStageAt - (Night == 2 ? 30 : 0);
        internal int FinalPhaseClock => FinalStageAt - (Night == 2 ? 30 : 0);
        internal IReadOnlyList<Vector3> ShelterRoute => shelterRoute;
        internal Pose? ShelterSpawn { get; private set; }

        internal void BeginCampaign()
        {
            Night = 1;
            if (bonusOrnaments != null)
                foreach (Ornament toy in bonusOrnaments)
                    toy.DeactivateForCampaign();
            ornaments = baseOrnaments;
        }

        internal void CycleReward(int direction)
        {
            if (!CanStartNextNight)
                return;
            int count = (int)NightReward.Shelter + 1;
            int next = (int)SelectedReward;
            do
            {
                next = (next + direction + count) % count;
            } while (SecondNightRules.Cost((NightReward)next) > Surplus);
            SelectedReward = (NightReward)next;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal void CompleteFirstNightForTest()
        {
            int target = Quota + SecondNightRules.Cost(NightReward.Shelter);
            foreach (Ornament ornament in ornaments)
            {
                ornament.Hang();
                OrnamentPoints += ornament.Points;
                if (OrnamentPoints >= target)
                    break;
            }
            FinishNight(Result.Won);
            Victory.Tick(0f, skip: true);
        }
#endif

        private void PrepareNight(bool advance)
        {
            if (advance && CanStartNextNight)
            {
                Reward = SelectedReward;
                Modifier = upcomingModifier != NightModifier.None ? upcomingModifier : (NightModifier)Random.Range(1, 4);
                Night++;
            }
            if (Night == 1)
            {
                Reward = SelectedReward = NightReward.None;
                Modifier = upcomingModifier = NightModifier.None;
            }
            else
            {
                if (bonusOrnaments == null)
                    CreateBonusOrnaments();
                ornaments = secondNightOrnaments;
            }

            ShelterSpawn = null;
            shelterRoute.Clear();
            strikeTarget = null;
            reinforcementSites = null;
        }

        private void CreateBonusOrnaments()
        {
            var extras = new List<Ornament>(3);
            foreach (string name in new[] { "CLOCK", "LONG ICICLE", "BLUE BAUBLE" })
            {
                Ornament source = Array.Find(baseOrnaments, item => item.Name == name);
                if (source == null)
                    continue;

                Transform original = source.Socket;
                Vector3 side = (original.position - TreeTarget);
                side.y = 0f;
                side = Vector3.Cross(Vector3.up, side.normalized);
                if (side.sqrMagnitude < .01f)
                    side = original.right;
                Vector3 position = original.position + side * .31f + Vector3.up * .15f;
                Transform socket = TreeOrnamentMount.Alternate(original, position);

                Transform copy = Object.Instantiate(source.Item, source.HomePose.position, source.HomePose.rotation);
                copy.name = source.Item.name;
                extras.Add(new Ornament(copy, socket, ReportOrnamentShatter));
            }
            bonusOrnaments = extras.ToArray();
            secondNightOrnaments = new Ornament[baseOrnaments.Length + bonusOrnaments.Length];
            Array.Copy(baseOrnaments, secondNightOrnaments, baseOrnaments.Length);
            Array.Copy(bonusOrnaments, 0, secondNightOrnaments, baseOrnaments.Length, bonusOrnaments.Length);
        }

        private void PrepareShelterStart()
        {
            if (Reward == NightReward.Shelter && layout != null &&
                layout.TryShelterStart(snow, controller.transform.position, shelterRoute, out Pose spawn))
            {
                ShelterSpawn = spawn;
                Statistics = new NightStatistics(spawn.position.y);
            }
        }

        private void ResetSnowmen(Transform primarySite)
        {
            snowmanPack.Reset(snowmen);
            snowmen.Clear();
            snowmen.Add(snowman);
            snowman.Reset(primarySite);
            if (Modifier != NightModifier.SnowmanHell)
            {
                foreach (Snowman enemy in reinforcements)
                    enemy.SetActive(false);
                return;
            }

            if (reinforcements.Count == 0)
            {
                var bodyPrefab = Resources.Load<GameObject>("Night Snowman");
                var ballPrefab = Resources.Load<GameObject>("Night Snowball");
                for (int i = 0; i < 4; i++)
                {
                    var body = Object.Instantiate(bodyPrefab).transform;
                    body.name = $"Snow Digger {i + 2}";
                    var projectile = Object.Instantiate(ballPrefab).transform;
                    var enemy = new Snowman(body, projectile, controller);
                    enemy.JoinPack(snowmanPack, dropsBucket: false);
                    reinforcements.Add(enemy);
                }
                snowman.JoinPack(snowmanPack, dropsBucket: true);
            }

            for (int i = 0; i < reinforcements.Count; i++)
            {
                Snowman enemy = reinforcements[i];
                Transform site = reinforcementSites != null && i < reinforcementSites.Count ? reinforcementSites[i] : null;
                if (site == null)
                    throw new InvalidOperationException("Snowman Hell needs five authored snowman locations.");
                enemy.SetActive(true);
                enemy.Reset(site);
                enemy.DelayFirstAttack(.55f * (i + 1));
                snowmen.Add(enemy);
            }
            Physics.SyncTransforms();
        }
    }
}
