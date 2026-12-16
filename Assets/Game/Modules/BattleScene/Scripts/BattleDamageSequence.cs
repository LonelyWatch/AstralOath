namespace AstralOath.Client.BattleScene
{
    internal static class BattleDamageSequence
    {
        internal readonly struct Hit
        {
            public readonly float At;
            public readonly int Amount;

            public Hit(float at, int amount)
            {
                At = at;
                Amount = amount;
            }
        }

        // The 100-point Violet demonstration shows two slashes, then three finishing blows.
        private static readonly int[] VioletCumulative = { 13, 29, 49, 72, 100 };

        public static Hit[] Build(int total, float[] hitTimes, float fallbackImpact) =>
            Distribute(total, hitTimes, fallbackImpact, null);

        internal static Hit[] VioletSlash(int total, float[] hitTimes, float fallbackImpact) =>
            Distribute(total, hitTimes, fallbackImpact, hitTimes?.Length == VioletCumulative.Length ? VioletCumulative : null);

        private static Hit[] Distribute(int total, float[] hitTimes, float fallbackImpact, int[] percentages)
        {
            if (hitTimes == null || hitTimes.Length == 0)
                return new[] { new Hit(fallbackImpact, total) };

            var hits = new Hit[hitTimes.Length];
            int assigned = 0;
            for (int index = 0; index < hits.Length; index++)
            {
                int cumulative = percentages == null
                    ? (int)((long)total * (index + 1) / hits.Length)
                    : (int)((long)total * percentages[index] / 100);
                hits[index] = new Hit(hitTimes[index], cumulative - assigned);
                assigned = cumulative;
            }
            return hits;
        }
    }
}
