namespace Snowball
{
    internal enum NightModifier { None, SnowmanHell, Blackout, Freeze }
    internal enum NightReward { None, Backpack, ExtraTime, Shovel, Shelter }

    internal static class SecondNightRules
    {
        internal static int Cost(NightReward reward) => reward switch
        {
            NightReward.Backpack => 2,
            NightReward.ExtraTime => 3,
            NightReward.Shovel => 4,
            NightReward.Shelter => 5,
            _ => 0
        };

        internal static string Name(NightReward reward) => reward switch
        {
            NightReward.Backpack => "BACKPACK",
            NightReward.ExtraTime => "+30 SECONDS",
            NightReward.Shovel => "BETTER SHOVEL",
            NightReward.Shelter => "LIT SHELTER START",
            _ => "NO GIFT"
        };

        internal static string Name(NightModifier modifier) => modifier switch
        {
            NightModifier.SnowmanHell => "SNOWMAN HELL",
            NightModifier.Blackout => "BLACKOUT",
            NightModifier.Freeze => "DEEP FREEZE",
            _ => ""
        };
    }
}
