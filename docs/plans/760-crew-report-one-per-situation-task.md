# 760 task - one crew report per situation

1. Remove `SubjectStacks` and its three uses in `DemoFreePlaySession.ScienceRun.cs`.
2. `RunCrewReport`: open the review only when the refusal is "holds a result".
3. Update tests (`Science703Tests`, `Science418Tests`, `Science405Tests`, `Ui412Tests`) and the harness step in `ScienceCheck.cs`.
4. Update docs/33, plans 703 and 746, `docs/00-project-plan.md` item 144.

Acceptance: same-situation second report refused; different situations both held (earlier moves to storage); Collect All takes all; build has 0 warnings.
