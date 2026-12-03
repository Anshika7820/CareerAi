namespace CareerAI.Backend.Engines
{
    /// <summary>
    /// Algorithmic Competency Scoring Engine
    /// Calculates calibrated proficiency scores, percentile rankings, and gap severity index.
    /// Part of the CareerAI Backend Architecture.
    /// </summary>
    public class CompetencyScoringEngine
    {
        public record CompetencyMetric(
            int SkillId,
            string SkillName,
            int CurrentScore,
            int RequiredBenchmark,
            int Deficit,
            string ProficiencyBand,
            double WeightFactor
        );

        /// <summary>
        /// Categorizes numerical score (0-100) into competency proficiency bands.
        /// </summary>
        public string ClassifyProficiencyBand(int score) => score switch
        {
            >= 85 => "Expert",
            >= 70 => "Proficient",
            >= 50 => "Developing",
            _ => "Novice"
        };

        /// <summary>
        /// Computes readiness index (0-100%) against target benchmark requirements.
        /// </summary>
        public double ComputeReadinessIndex(IEnumerable<(int current, int required, string priority)> skills)
        {
            double totalWeight = 0;
            double weightedScore = 0;

            foreach (var (current, required, priority) in skills)
            {
                double weight = priority.ToLowerInvariant() switch
                {
                    "high" => 1.5,
                    "medium" => 1.0,
                    _ => 0.75
                };

                double ratio = required > 0 ? Math.Min(1.0, (double)current / required) : 1.0;
                weightedScore += ratio * 100 * weight;
                totalWeight += weight;
            }

            return totalWeight > 0 ? Math.Round(weightedScore / totalWeight, 1) : 0;
        }

        /// <summary>
        /// Generates prioritized recovery actions for identified skill gaps.
        /// </summary>
        public List<CompetencyMetric> PrioritizeRecoveryGaps(
            IEnumerable<(int skillId, string name, int current, int required, string priority)> gaps)
        {
            return gaps
                .Where(g => g.current < g.required)
                .Select(g => new CompetencyMetric(
                    g.skillId,
                    g.name,
                    g.current,
                    g.required,
                    g.required - g.current,
                    ClassifyProficiencyBand(g.current),
                    g.priority.ToLowerInvariant() == "high" ? 1.5 : 1.0
                ))
                .OrderByDescending(m => m.Deficit * m.WeightFactor)
                .ToList();
        }
    }
}
