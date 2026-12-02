# Evaluate selection and output separately

## Build cases before running models

Each case file names its containing skill directory. Use `{skill, queries:[{query, shouldTrigger, sibling?}]}` for routing and `{skill_name, evals:[{id, name, prompt, expected_output, assertions}]}` for output. In `trigger.json`, write at least three natural requests that should select the skill and three near misses with the expected sibling. Add an unrelated control request, with no sibling, expected to select no Cratis skill. Hide skill names and distinctive phrases copied from descriptions. Validate that expected routes exist in the install; an unknown target is an invalid case, not a routing miss. Repeat routing after description changes.

In `evals.json`, keep one to three realistic output tasks. Have someone blind to the candidate write them in an unseen domain. Specify inputs and observable outcomes, not the steps in the reference. For example, ask for a profile that delivers a scoped constraint to one audience but not another. Score whether the intended install gets the constraint and whether the unrelated install remains unchanged, not whether the answer uses a particular heading. Include a consequential failure case, such as a filtered install that silently loses a capability, and assert that the answer detects and prevents it.

For authored guidance, include must-not-have assertions for shared fictional example names and package version numbers. Use one independently checkable assertion per decision. Verify required API shapes in released source; accept equivalent valid forms. State the denominator and any safety-critical failures separately so a high average cannot hide a bad default. Use development cases to tune. Seal a disjoint held-out set; once its misses influence a rewrite it is no longer held out.

## Compare frozen installs on request

Model runs cost money: use static validation by default, never run behavioral comparisons in CI. When requested, freeze two isolated arms: final candidate installed normally and clean control without the target skill. For a requested replacement claim, separately compare candidate with the frozen previous corpus. Hold sibling skills, harness, model, permissions and settings constant. Start each task in fresh context; install normally and do not preload the answer for routing. Record the selected skill separately from the generated result. Keep results and transcripts untracked, in an ignored scratch directory, and summarize them for reviewers rather than in the skill.

For a replicated held-out comparison, repeat the paired trial three times within the approved budget. Blind the grader to arm and rotate presentation order. Map labels such as “Candidate A” and “A” to the same expected slot; reject duplicates, missing grades, unknown labels and incomplete denominators before aggregating. Journal completed trials so a timeout resumes missing calls rather than selecting favorable reruns.

## Interpret and report

Compare per-assertion and routing pass rates against contemporaneous controls. Triage misses as assertion defect, guidance defect or both, with source evidence. Never patch guidance to satisfy a false assertion. Regrade all arms after rubric repairs. After content changes use fresh held-out cases for the reported comparison, including a new baseline, not just previously failing tasks. Say explicitly if code was graded as text rather than executed. Report sanitized counts, variance across runs and failure classes; absent model runs mean unverified behavior, not a pass.
