# Bug reports

1. Record the symptom, expected behavior, affected actor and data, and environment. Check the module spec and the business contract, and clarify any ambiguity that could change the expected result.
2. Reproduce on the unchanged code with the smallest regression test at the right layer. For browser issues, also reproduce in the live Docker Compose app. Add a live Playwright test only when browser behavior or stack wiring is the defect. Capture the exact failing assertion or the manual steps and result. A test that fails on setup, permissions or missing fixtures proves nothing.
3. Investigate UI, API, validation, persistence, data, permissions and history until the root cause is clear, then pick the smallest complete fix.
4. Rerun the reproduction and nearby regression checks, including negative paths. Report before and after evidence. An issue is fixed only when its original symptom is verified gone.

When automation is impractical, reproduce and record by hand before editing, then add an executable regression test where feasible. Change a failing test only after proving whether the test or the product is wrong.
