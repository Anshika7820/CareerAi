namespace CareerAI.Backend.Engines
{
    /// <summary>
    /// SIH-1666 Student Risk Detection & Triage Engine
    /// Detects disengagement, critical competency deficits, and stagnation.
    /// Part of CareerAI Backend Architecture.
    /// </summary>
    public class StudentRiskDetector
    {
        public record RiskEvaluationResult(
            bool IsAtRisk,
            string? RiskCategory,
            string? RiskNotes,
            int SeverityScore // 0 (nominal) to 100 (critical)
        );

        /// <summary>
        /// Evaluates a student's current trajectory, assessment history, and engagement patterns.
        /// </summary>
        public RiskEvaluationResult EvaluateStudentRisk(
            int completedAssessments,
            int averageScore,
            int criticalSkillGapsCount,
            DateTime? lastActiveAt,
            DateTime? lastAssessmentDate)
        {
            var now = DateTime.UtcNow;
            int severity = 0;
            var riskFactors = new List<string>();
            string? primaryCategory = null;

            // Factor 1: Engagement recency
            var daysInactive = lastActiveAt.HasValue ? (now - lastActiveAt.Value).TotalDays : 999;
            if (daysInactive > 21)
            {
                severity += 35;
                riskFactors.Add($"Inactive for {Math.Round(daysInactive)} days");
                primaryCategory = "Engagement Disconnect";
            }

            // Factor 2: Assessment participation
            if (completedAssessments == 0)
            {
                severity += 30;
                riskFactors.Add("No completed diagnostic assessments");
                primaryCategory ??= "Low Diagnostic Participation";
            }
            else if (averageScore < 45)
            {
                severity += 40;
                riskFactors.Add($"Low average diagnostic score ({averageScore}%)");
                primaryCategory = "Academic Deficit";
            }

            // Factor 3: High critical gaps against target role
            if (criticalSkillGapsCount >= 3)
            {
                severity += 35;
                riskFactors.Add($"{criticalSkillGapsCount} major competency bottlenecks");
                primaryCategory ??= "Critical Skill Deficit";
            }

            bool isAtRisk = severity >= 40;
            string? notes = isAtRisk ? string.Join("; ", riskFactors) : null;

            return new RiskEvaluationResult(
                isAtRisk,
                isAtRisk ? (primaryCategory ?? "General Underperformance") : null,
                notes,
                Math.Min(100, severity)
            );
        }
    }
}
