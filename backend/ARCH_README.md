# CareerAI Backend Architecture

This directory houses the core business logic, algorithmic micro-engines, and security services powering the CareerAI portal.

## Submodules

1. **`Engines/CompetencyScoringEngine.cs`**:
   - Computes weighted readiness indexes against career benchmark profiles.
   - Classifies proficiency bands (`Novice`, `Developing`, `Proficient`, `Expert`).
   - Prioritizes recovery gaps according to skill demand and bottleneck severity.

2. **`Engines/StudentRiskDetector.cs`**:
   - Implements SIH-1666 predictive early intervention logic.
   - Evaluates academic stagnation, assessment disengagement, and critical competency deficits.
   - Feeds alerts directly into the Counsellor Oversight Dashboard.

3. **`Engines/SandboxExecutionEngine.cs`**:
   - Multi-language code evaluation runner supporting Java, C++, Python, and C#.
   - Validates syntax, structure, test case inputs, memory constraints, and runtime limits.

4. **Controllers & Services Integration**:
   - Services (`Services/AssessmentService.cs`, `Services/SkillGapService.cs`, `Services/AuditService.cs`) invoke these domain engines to ensure separation of concerns and maintainability.
