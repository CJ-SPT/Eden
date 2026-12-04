# Recommended operations

Eden hosts a portion of the pinned recommendation category `2126`. The catalog selects the operations and their
ordered tasks. A task can require an amount of ore extracted, material reprocessed or items delivered from a
personal manufacturing job, with matching type, group and category filters. Six market recommendations count personal
buy orders. The mounted build contains 125 eligible recommendations across these activities. Other published
recommendations in the native tree stay locked.

A selected pilot can start a recommendation in known space and pause or resume its current task. Each pilot has
one active recommendation. Repeating its activation keeps the current progress and pause state. Starting a different
recommendation starts its task sequence from the beginning. Completed recommendations remain in the pilot's history
and can replay when their published definition permits it.

The mining, refining and manufacturing owners write progress in the same transaction that commits the work. Mining
counts extracted units, refining counts consumed input, and manufacturing counts items from a delivered personal job.
Only the current matching task advances, and the count stops at its published requirement. The operation completes
after the last task. The category completes after all hosted recommendations have been completed at least once.
The current selection, paused task, progress and completion history survive a checkpoint and reopen.

The native activation update initializes the selected task. The session sends task completion and category updates
from committed revisions. A progress request returns partial counts and the current state of the recommendation tree.
This hosted path provides progress tracking for existing gameplay. The shipped tutorial scenes, scripted operation
sites and reward-bearing recommendations have separate content requirements.

| Native call | Result |
| --- | --- |
| `get_character_progress()` | Category dictionary containing lists of `(operationID, state, tasks)`. Every task is a `(taskID, state, count)` tuple. |
| `get_active_category_id()` | Category `2126` while a recommendation is active, or Python `None`. |
| `get_category_state(categoryID)` | Native category state for a published category. |
| `is_category_complete(categoryID)` | Whether the pilot has finished the hosted recommendations in the category. |
| `get_operations_completed_at_least_once(categoryID)` | Sorted operation IDs from the pilot's durable history. |
| `activate_operation_in_solar_system(categoryID, operationID)` | Starts an eligible recommendation, returns a Python boolean and publishes its native activation update. |
| `block_task(categoryID, operationID, taskID)`, `unblock_task(categoryID, operationID, taskID)` | Pause or resume the current task and return Python `None`. |
| `process_client_event(eventType, extra_data={"typeID": typeID}, amount=1)` | Consumes one matching committed buy-order receipt and returns Python `None`. |

## Market order recommendations

The stock client asks `can_character_play_the_tutorial(characterID)` before activating its shared operations UI and event
forwarding. Eden enables that gate for the selected pilot when the resident world has hosted recommendations. The AIR scenario
uses its own enable flag and category. AIR stays disabled and its category stays locked by the hosted recommendation service.
On reconnect, the pinned controller sends `start_site` after selecting a persisted active operation. For hosted recommendations,
that compatibility call resumes observation of the pilot's active task. Scripted sites still require their own runtime.

Placing a personal buy order with a positive duration records a receipt for the current eligible recommendation in the same
transaction as the order. The order receipt survives a checkpoint and reopen. The native callback must name the same item type
and can consume only one receipt. Immediate purchases, corporate orders, rejected orders and work done while paused earn no
receipt. Switching recommendations discards unconfirmed receipts. Repeating a callback after its receipt was used has no effect.

In build `3662168`, `operations/common/util.pyj` guards the common operations UI, and `storylines/client/airnpe.pyj` checks the
separate `air_npe` flag. `eve/client/script/ui/services/marketsvc.pyj` emits `OnClientEvent_OrderPlaced` after the market responds.
`monolith_task_tracker/client/eventHandler.pyj` forwards one `client_marketOrderPlaced` event per reported item type. Mounted
`client/achievementevents` event `36` links the report to the six buy-order tasks in recommendation category `2126`.
EVE.js's `operationsManagerService.js` exposes the availability RPC and records client event arguments. Eden validates the
event against the transaction that charged and placed the order. [EVE University Trading](https://wiki.eveuniversity.org/Trading)

## Recommendation tree state, December 4, 2026

Idle recommendations use native `LOCKED` (0) in `get_character_progress`, including recommendations the pilot can start.
The client determines whether it can offer a recommendation from its prerequisites and completion state. Eden still checks
eligibility on activation. The selected recommendation uses `ACTIVE` (1) or `REACTIVATED` (4), and finished idle
recommendations use `COMPLETE` (3).

The December 4 LogLite capture reported multiple active operations in recommendation category **2126**. In pinned build
**3662168**, `operations/common/util.pyj` (`ca88559d94bf`) includes `AVAILABLE` (2) in `is_operation_active`.
`operations/common/progression.pyj` (`f3e707c56811`) uses that predicate to find the active node and validate each tree.
Eden previously sent `AVAILABLE` for every eligible idle recommendation, which could also make the client resume the
wrong recommendation on reconnect. `operations/client/operationscontroller.pyj` (`067eb11a0a9a`) checks prerequisites
separately in `is_operation_offered`. EVE.js **261130.2** also publishes `LOCKED` for idle recommendations in its captured
fresh-pilot progress reply. [AIR Career Program](https://wiki.eveuniversity.org/AIR_Career_Program)

**Automated validation.** The exact `NativeRecommendedOperationTracksOnlyCommittedOreAndRestoresItsProgress` and
`NativeRecommendedBuyOrderNeedsAnOwnCommittedReceiptAndConsumesItOnceAfterReopen` filters passed both tests in 19.32 seconds
after a 76.14-second build. The refinery test checks the serialized status before activation, after reconnect, after completion
and on replay, along with actual task progress.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Source evidence

Pinned build `3662168` archive SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
`operationsController.pyj` consumes the nested character progress, passes category and operation IDs to activation,
passes task IDs to the pause and resume methods, and reads `OnOperationsProgressReset`, `OnOperationTaskCompleted`,
`OnOperationCategoryCompleted` and `OnOperationDeactivated`. `operations/common/const.pyj` defines the native states
and the recommendation category. `fsdloaders.pyj` names the catalog inputs. The mounted `client/achievementevents`
defines `3` as `totalMined`, `4` as `typeManufacturedCount` and `72` as `reprocessingInput`.

Local EVE.js `261130.2` `server/src/services/character/operationsManagerService.js` corroborates the nested
progress shape. Its SHA-256 is `368d113942bca7753e2b8fbe70df6cbebe6cb8ecaa58cfcbdc9bf5e05fb053f1`.
Eden consumes the pinned recommendation definitions and its own committed activity. Authentic task
definitions are mounted locally and no retail scenario layouts are included in the hosted feature.
[EVE University AIR New Player Experience](https://wiki.eveuniversity.org/AIR_New_Player_Experience)

`get_mission_avoidance_systems()` appears in the pinned controller's cached membership helper. The pinned source has no
direct caller of that helper. EVE.js names a separate `character_tutorial_system_avoidance` collection. Eden has no hosted
tutorial policy for that collection. The client autopilot avoidance list follows its own route preferences.
[EVE University Autopilot avoidance](https://wiki.eveuniversity.org/Autopilot_avoidance)

### Private operation site evidence

The pinned controller sends `start_site(categoryID, operationID)` for the active operation. The destination controller calls
`keeper.GetOperationSpawnpointSolarSystem(characterID, siteID)`. In flight, the task panel checks `keeper.IsOperationSite(siteID)`
and the warp menu checks the bound park's `GetOperationSpawnpointPosition(siteID)` before submitting the operation dungeon warp.
These calls depend on a pilot's actual site instance and its authoritative system, position and membership.

Build **3662168** loads operation IDs, task lists, category trees and site connections from local FSD. The server can publish
progress for those mounted definitions. An original operation definition would also need to be available to the client.
The `shouldSpawn` field specifies immediate spawning. The stock warp button checks site relevance, destination and distance.

Eight mounted operations have site connections. The graph-free, zero-reward operation **2397** uses site **36** and dungeon
**6433**. Its school-system rule resolves the destination through the local school map, bypassing the keeper solar-system call.
Its tasks still require an authored dungeon trigger and specific navigation and combat outcomes. AIR operations **2423** and
**2433** use sites **2063** and **2064** and client graphs **3** and **30**. Only **2064** is marked for immediate spawning.
Its eight tasks require named fleet, combat and ship and pod loss events. The legacy combat operations **2402**, **2403**,
**2404**, **2405** and **2407** use sites **2056**, **40**, **41**, **42** and **2059**. Each specifies an ISK or item reward
alongside its authored tasks. Recommendation category **2126** and user-test category **2132** contain zero site connections.
The existing resume call serves the active recommendation task.
[EVE University AIR New Player Experience](https://wiki.eveuniversity.org/AIR_New_Player_Experience)

### AIR startup and skip dependencies

Build `3662168` `storylines/common/airnpeconstants.pyj` identifies server master node graph **49**, client master graph
**716**, ten authored stages, and active, completed and skipped states **1–3**. The mounted graph data contains the
masters and operation graph **30**. The startup category **2122** expects the wreckage and boarding introduction, a fleet
follow and repair sequence, then the encounter at site **2064** and station handoff. `airnpe.pyj` listens for
`OnAirNpeStateChanged(characterID, state)`. The active experience also reads graph 716's `mission_focused` blackboard value.
The skip button invokes `skip_air_npe()` after confirmation. A hosted skip requires the same resident lifecycle to
release the current instance, restore the pilot's location and controls, and advance the selected character's state.

EVE.js 261130.2 `airNpeRuntime.js` and `airTutorialDefinition.js` corroborate the ten-step sequence, the server's graph
launch notification, linked room and character state, and world checks on objective events. Eden's current world does not
execute the server graph, companion orders, the staged ship and capsule loss, or the tutorial-to-station handoff. The
mounted recommendations in **2126** have no `clientSkipConditions` tasks. The native `skip_task` trigger therefore has no
applicable hosted task. The opt-in [keeper navigation exercise](catalog.md#keeper-private-navigation-playtest) uses its own
QA lifecycle and provides no AIR progression.
[EVE University AIR New Player Experience](https://wiki.eveuniversity.org/AIR_New_Player_Experience)

## Automated validation

The `Test-Feature.ps1` filter matched four tests by fully qualified method name. All four passed in 30.88 seconds.

- `ReprocessingTests.NativeRecommendedOperationTracksOnlyCommittedOreAndRestoresItsProgress` checks the native request and reply
  shapes, current task ownership, duplicate activation, pause, rejected work, replay, and checkpoint and reopen.
- `ReprocessingTests.ConvertsCompleteBatchesAtomicallyAndPreservesLeftoversAcrossRestart` checks refinery custody and durability.
- `MiningTierTests.DeepCoreMiningProducesOreThatRefinesToMorphite` checks extraction and refining.
- `BulkIndustryDeliveryTests.ResidentBulkDeliveryRollsBackRejectedJobsAndRetriesFailedCheckpointWithoutDuplicatingOutput`
  checks delivery rollback and retry.

`catalog_setup_test.py` passed nine tests in 2.33 seconds. CSharpier passed on the nine hosted-operation code and fixture
files, and `check_formatting.py` passed the repository line-width check.

`PersonalMarketTests.NativeRecommendedBuyOrderNeedsAnOwnCommittedReceiptAndConsumesItOnceAfterReopen` passed in 24.75 seconds
after a 64.65-second build. It covers recommendation eligibility, inactive and wrong-category resume, reconnect, rejected,
immediate and foreign orders, item matching, checkpoint reopen and one-time receipt use. The combined `Test-Feature.ps1`
filter repeated that test with `PersonalMarketTests.FullyFundedBuyOrdersRefundPriceImprovementAndDoNotChargeTheWalletTwice`,
`PersonalMarketTests.NativeBuyMinimumVolumeSurvivesCheckpointAndAllowsOnlyTheFullFinalRemainder` and the refinery recommendation
test above. All five cases passed in 25.27 seconds after a 39.98-second build. The pinned route classifier passed 21 checks
in 0.95 seconds, catalog setup passed nine in 2.29 seconds, and CSharpier and the repository line-width check passed.

## Live acceptance

Not performed; agent client testing is disabled.

## Optional maintainer checks

None.
