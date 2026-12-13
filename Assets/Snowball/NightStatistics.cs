using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Snowball
{
    internal sealed class NightStatistics
    {
        private readonly HashSet<Transform> locations = new();
        private readonly HashSet<Transform> mines = new();
        private readonly float startHeight;
        private float chaseDuration;
        private float longestChase;
        private float deepestPoint;

        internal int Digs;
        internal int ChasesEscaped;
        internal int OrnamentsRecovered;
        internal int GiftsOpened;
        internal int SnowmanHits;
        internal int SnowballsAvoided;
        internal int SnowballStuns;
        internal int BucketSaves;
        internal float DistanceTravelled;
        internal float LongestGarland;

        internal NightStatistics(float startHeight) => this.startHeight = startHeight;

        internal void TrackChase(float delta, bool pursuing)
        {
            if (!pursuing)
            {
                chaseDuration = 0f;
                return;
            }

            chaseDuration += delta;
            longestChase = Mathf.Max(longestChase, chaseDuration);
        }

        internal void Explore(RoundLayout layout, Vector3 feet, Vector3 center)
        {
            deepestPoint = Mathf.Max(deepestPoint, startHeight - feet.y);
            layout?.VisitLocations(center, locations, mines);
        }

        internal string Build(int elapsed, int remaining, bool won, int ornamentsLost, int locationTotal, int mineTotal)
        {
            var entries = new List<(string Text, int Score)>
            {
                ($"TIME PLAYED   {Clock(elapsed)}", won && elapsed <= 180 ? 52 : 12),
                ($"DISTANCE TRAVELLED   {Metres(DistanceTravelled)}", DistanceTravelled >= 150f ? 60 : DistanceTravelled >= 60f ? 33 : 8),
                ($"DEEPEST POINT   {Metres(deepestPoint)}", deepestPoint >= 10f ? 63 : deepestPoint >= 5f ? 38 : 4),
                ($"DIGS   {Digs}", Digs >= 65 ? 62 : Digs >= 25 ? 41 : 6)
            };

            if (won && remaining <= 90)
                entries.Add(($"TIME TO SPARE   {Clock(remaining)}", remaining <= 15 ? 115 : remaining <= 45 ? 95 : 70));
            if (longestChase >= 12f)
                entries.Add(($"LONGEST CHASE   {Clock(Mathf.FloorToInt(longestChase))}", longestChase >= 45f ? 108 : longestChase >= 25f ? 86 : 59));
            int explored = locations.Count + mines.Count;
            if (locationTotal > 0 && locations.Count > 0)
                entries.Add(($"PLACES EXPLORED   {explored} / {locationTotal}", explored >= 3 ? 84 : 56));
            if (mineTotal > 0 && mines.Count > 0)
                entries.Add(($"MINES EXPLORED   {mines.Count} / {mineTotal}", mines.Count == mineTotal && mines.Count > 1 ? 80 : mines.Count >= 2 ? 70 : 56));
            if (LongestGarland >= 5f)
                entries.Add(($"LONGEST GARLAND   {Metres(LongestGarland)}", LongestGarland >= 20f ? 96 : LongestGarland >= 12f ? 78 : 53));

            AddCount("CHASES ESCAPED", ChasesEscaped, 69, 3, 93);
            AddCount("ORNAMENTS RECOVERED", OrnamentsRecovered, 95, 2, 110);
            AddCount("ORNAMENTS LOST", ornamentsLost, 39, 2, 67);
            AddCount("GIFTS OPENED", GiftsOpened, 50, 3, 74);
            AddCount("SNOWMAN STRUCK", SnowmanHits, 54, 2, 76);
            AddCount("SNOWBALLS AVOIDED", SnowballsAvoided, 44, 3, 80);
            AddCount("SNOWBALL STUNS", SnowballStuns, 112, 2, 120);
            AddCount("BUCKET SAVES", BucketSaves, 102, 2, 102);

            // Ties vary between summaries without touching the random state used for the level.
            var random = new System.Random();
            return string.Join("\n", entries.OrderByDescending(entry => entry.Score)
                .ThenBy(_ => random.Next()).Take(4).Select(entry => entry.Text));

            void AddCount(string label, int value, int score, int milestone, int milestoneScore)
            {
                if (value > 0)
                    entries.Add(($"{label}   {value}", value >= milestone ? milestoneScore : score));
            }
        }

        private static string Clock(int seconds) => $"{seconds / 60:00}:{seconds % 60:00}";
        private static string Metres(float distance) => $"{Mathf.FloorToInt(distance)} M";
    }
}
