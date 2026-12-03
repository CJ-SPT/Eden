# Recommended operations

Eden hosts a portion of the pinned recommendation category `2126`. The catalog selects the operations and their
ordered tasks. A task can require an amount of ore extracted, material reprocessed or items delivered from a
personal manufacturing job, with matching type, group and category filters. The mounted build contains 119 eligible
recommendations across those activities. Other published recommendations in the native tree stay locked.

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

## Live acceptance

Not performed; agent client testing is disabled.

## Optional maintainer checks

None.
