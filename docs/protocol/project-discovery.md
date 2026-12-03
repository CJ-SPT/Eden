# Project Discovery local geometry training

Eden hosts original geometric exercises for the pinned Project Discovery polygon interface. Each task presents a generated plot of
two to five point clusters. The resident world keeps the selected pilot's assignment, evaluates their polygons against the exercise
geometry, and records the score, local rank experience, and tutorial progress in the same commit. The exercise data is synthetic and
has no connection to scientific projects or retail samples. The existing Analysis Kredit wallet remains readable through its own
service route. Local exercises award only their own experience.

## Calls and state

| Calls | Native request and reply |
| --- | --- |
| `is_enabled`, `initialize_tutorial_status`, `get_tutorial_completion_status` | No arguments. Boolean availability and selected pilot tutorial completion. |
| `get_new_task` | No arguments for a regular exercise. Tutorial callers pass the pinned lesson code as `original_code` and `is_tutorial_task=True`. The reply contains `taskID` and `assets.url` with the generated PNG, plus its dimensions. |
| `post_classification` | Result and duration dictionaries. The result supplies `skip` and `polygons`, with a list of normalized `vertices` per polygon. The response includes score, local experience, aggregate accuracy, and the completed task's solution. |
| `get_player_state`, `get_player_statistics` | The state is a `util.KeyVal` with rank, experience, Analysis Kredit balance and tutorial flags. Statistics include `project.score` for the native header and local totals. The stock callers supply `get_history` either by position or by keyword. |
| `get_total_needed_xp`, `get_maximum_bonus_samples`, `get_remaining_bonus_samples` | Scalar experience threshold for a positive rank and the daily bonus allowance and remainder. |
| `get_tutorial_level`, `get_tutorial_xp_reward`, `get_is_player_entitled_to_tutorial_reward` | The local guided level, experience amount, and eligibility flag. |
| `increase_tutorial_level`, `reset_tutorial`, `skip_tutorial`, `give_tutorial_rewards` | Level advancement requires verified lesson work. Reset clears tutorial flags and pending tasks. Skip sets the viewing preference and, when all lesson proofs are present, settles tutorial experience. The explicit claim returns a Boolean. |
| `fix_task_id` | The content role can select a local sample number from 1–4096 for new regular assignments, or pass 0 to clear the pin. The call returns Python None and preserves the pending assignment and receipt. |

The pinned drawing code sends bottom-up vertex fractions and inverts them when showing the solution. Eden converts those fractions
at the wire boundary, uses a fixed 64 × 64 scoring grid, bounds vertices and polygons, and rejects intersecting polygons. It derives
score and experience from the active assignment, independently of client timing and claimed reward fields. A second submission for
the current assignment receives the saved receipt when the polygons match. A different submission for the consumed assignment is
rejected. The server issues a fresh regular exercise after consumption, enforces a one-second submission cadence, and doubles
experience for the first five passing regular samples per UTC day. Tutorial experience requires independently verified scores above
50% for all five exercises and can be earned once per pilot. The `OnPlayerStateUpdated` notification carries the updated KeyVal.

The launcher API serves deterministic PNGs from `/discovery-training/v1/{key}.png` using the configured gateway host and launcher
API port. The public images contain only synthetic dots, and the numeric image key is separate from the pilot's private assignment.
World schema 290 adds one resident checkpoint row per pilot, removed with the pilot. A content-role pin selects the image key one below
the supplied sample number. Pinned practice returns a score and solution for diagnosis and leaves normal experience, bonus allowance,
tutorial progress, and aggregate accuracy intact.

The fixed inventory still contains `get_project_id` and `new_training_task` from the subcellular project. In pinned
`projectdiscovery/client/projects/subcellular/tutorial.pyj`, the first call supplies the project prefix for a lesson number.
`new_training_task` takes `projectID * 10_000_000 + lesson` and returns `taskId`, `assets.url` and class IDs in `solution`.
The tutorial checks the answer locally and advances with a zero-argument request. The active local window selector in
`projectdiscovery/client/windowclass.pyj` opens the polygon project from Neocom and the Agency. Its window map contains
the polygon and exoplanet projects. The original archive references the subcellular window only in its own module.
EVE.js **261130.2** marks the legacy request unavailable. Both pairs remain open.
[EVE University Human Protein Atlas tutorial](https://wiki.eveuniversity.org/Project_Discovery%3A_Human_Protein_Atlas)

## Evidence

The build 3662168 original archive SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. These are SHA-256 digests of extracted bytecode or reference
source. EVE.js 261130.2 corroborates the active wire maps and KeyVal reply shape. All exercise geometry, image generation, and
scoring rules are from Eden.

| Artifact | SHA-256 |
| --- | --- |
| `projectdiscovery/client/windowclass.pyj` | `4f88cdaf2a17ac034428d3efbb7b193ba757adbcdeb646950d32e48c5c6e226b` |
| `projectdiscovery/client/projects/subcellular/tutorial.pyj` | `f4427c48de8c753336c88dae3c7656998057f52477a24f763a651988c46ac09a` |
| `projectdiscovery/client/projects/covid/gameplaymodes/covidproject.pyj` | `94006326305676775e267c702c67cf0c98fa24dde174a275d027f9c13a36fcd0` |
| `projectdiscovery/client/projects/covid/gameplaymodes/tutorial/tutorialproject.pyj` | `0712b402175bcedde9c0b82d7023b6a21f468548971e491b2fd5562be682bc44` |
| `projectdiscovery/client/projects/covid/gameplaymodes/tutorial/twogates.pyj` | `ed03645743b4563093f1f6f59f3dc79ea24fe74c014118494396aa5894629a59` |
| `projectdiscovery/client/projects/covid/gameplaymodes/tutorial/tryuntilpass.pyj` | `b08f951e4fb01945edb2ff333a8ca74eb5c089fcc7562513a91e12201861b236` |
| `projectdiscovery/client/projects/covid/service.pyj` | `48c362e907b70ecdbc01b0e5d7a6f249e666585701b78335150bda82f0c05d41` |
| `projectdiscovery/client/projects/covid/ui/devpopup.pyj` | `c5560194dbca2b985533714c3aa979c53708efa3aae4ddfb2def27311750b61b` |
| `projectdiscovery/client/ui/projectdiscoveryheader.pyj` | `5386bb4b33be4e3de2ed5b305e854b20a87f3ddc01ac6502baaf5b437943738b` |
| `drawingpolygon/drawingarea.pyj` | `bea880a1a00c38e856bc98a71d8231acb6c96c0ea547bfcfcc51f99cd3b7d8d2` |
| EVE.js `server/src/services/character/projectDiscoveryService.js` | `215f43bcb50c5b0fdc20abc93325ba48736328774db637f1cf6749c5b6ed0934` |
| EVE.js `server/src/services/character/projectDiscoveryRuntime.js` | `cf828e2ef1a3bc26d6dd41ad56445a4d26fa03aa48239d9461eea671a05759d0` |

The public documentation provides gameplay context for polygon tracing, tutorials, and feedback.
[EVE University Project Discovery guide](https://wiki.eveuniversity.org/Project_Discovery%3A_Flow_Cytometry)
[CCP Project Discovery overview](https://www.eveonline.com/discovery)

**Automated validation.** `Test-Feature.ps1 -Filter` matched and passed the three exact cases below. The build took 44.29 s and
the test runner took 22.71 s. The checks cover wire replies, checkpoint replay, diagnostic authorization, tutorial proof and payout,
and the launcher API image route.

- `Eden.Protocol.Tests.Exploration.ProjectDiscoveryTests.NativeTaskScoresOriginalGeometryAndReplaysAcrossCheckpoint`
- `Eden.Protocol.Tests.Exploration.ProjectDiscoveryTests.TutorialExperienceRequiresAllVerifiedLessons`
- `Eden.Protocol.Tests.Launcher.LauncherApiTests.PublicDiscoveryImagesAreBoundedAndCacheable`

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open Project Discovery after selecting a pilot and complete a guided exercise. Confirm that the original
plot loads and the solution overlays the plotted clusters.
