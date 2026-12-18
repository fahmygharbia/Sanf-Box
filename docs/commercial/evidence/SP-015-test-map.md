# SP-015 - the milestone-to-test map

The acceptance line for this milestone asks for a report of the exact revision, the tests, the errors and the skips. This is that
report, and it is written so it can be reproduced rather than believed: the inventory is printed by `tools/test-inventory.sh`, which
counts the same thing the documentation guard counts, and the totals are the last full run on this revision.

## The revision

Every number here was measured on `f7b5f7e` on `execution/commercial-launch`, the tip whose CI run
[50373123522](https://github.com/fahmygharbia/Sanf-Box/actions/runs/50373123522) is green in every job. The totals are from a full local
run of that commit; the database cases skip here because this machine has no engine, and CI is where they run, which is why the skip
count in the table below is large and the one in CI is zero.

## The suite, as it runs

| Project | What it needs | Where it runs |
|---|---|---|
| Unit | nothing | Build, format and test |
| Sources | nothing | Build, format and test |
| Documents | nothing | Build, format and test |
| Integration | nothing | Build, format and test |
| Architecture | nothing | Build, format and test |
| Images | nothing | Build, format and test |
| Database | a SQL Server engine | Database |

The Database project runs against SQL Server and, for every case written as an abstract class with two subclasses, against PostgreSQL
as well - an earlier version of this file said SQLite, which the suite has never used. It is the one suite that cannot run without an
engine: locally those cases skip, and CI runs them with `SANF_REQUIRE_LIVE_DB=1` plus a check that the skip count is zero and that at
least seventy-six database cases ran (`.github/workflows/ci.yml`). A local run therefore reports a large skip count that CI does not,
and the two numbers mean different things.

The two browser walks are steps in the `Browser walk` job rather than test cases, because they drive Chrome against a running API.
`evidence/SP-015-walks.md` says what each asserts.

## The last full run

| Measure | Value |
|---|---|
| Test cases | 1212 |
| Passed | 937 |
| Failed | 0 |
| Skipped | 275 |

The skips are the database and integration cases that need an engine this machine does not have, plus the cases written for both
engines that only CI runs. CI is where that number becomes zero, and the `Database` job is green on the run above.

## Which test file sits with which milestone

This is an index by name, not a claim that a file proves a clause: the per-clause proof lives in each milestone's own evidence file,
and the ledger row names it. A file that proves two milestones appears under both.

### SP-001 - Baseline and regression reproduction

| Test file | Project | Cases |
|---|---|---|
| `AuthenticatedRouteTests` | Database | 39 |
| `CompositionTests` | Database | 1 |
| `LiveDatabaseCollectionTests` | Database | 1 |
| `DatabaseMigrationTests` | Integration | 7 |
| `ReadinessTests` | Unit | 3 |

### SP-002 - Pilot security and controls

| Test file | Project | Cases |
|---|---|---|
| `CredentialCipherTests` | Integration | 6 |
| `ProviderCredentialStoreTests` | Integration | 4 |
| `AgentDirectedContentTests` | Sources | 9 |
| `AccountTests` | Unit | 13 |
| `EgressGuardTests` | Unit | 1 |
| `GuardedConnectionTests` | Unit | 6 |
| `OutboundEmailLogTests` | Unit | 3 |
| `PasswordResetTests` | Unit | 6 |
| `PrivateChannelTests` | Unit | 2 |
| `RefusalBodyTests` | Unit | 2 |
| `SecuritySwitchTests` | Unit | 5 |

### SP-003 - Supplier and source management

| Test file | Project | Cases |
|---|---|---|
| `SupplierContactStoreInMemoryTests` | Database | 4 |
| `SupplierContactStoreTests` | Database | 4 |
| `SupplierDirectoryDatabaseTests` | Database | 11 |
| `TypedSupplierContactTests` | Database | 2 |
| `ContactLinkTests` | Unit | 5 |
| `ContactValueTests` | Unit | 1 |
| `SupplierSourceTests` | Unit | 10 |

### SP-004 - Canonical result and freshness model

| Test file | Project | Cases |
|---|---|---|
| `CatalogueCompositionTests` | Database | 2 |
| `CatalogueDatabaseTests` | Database | 12 |
| `OfferFieldFreshnessDatabaseTests` | Database | 6 |
| `OfferSearchDatabaseTests` | Database | 4 |
| `OfferSearchOnTheRealModelTests` | Database | 3 |
| `StoreFieldRuleTests` | Sources | 5 |
| `BuildOwnershipTests` | Unit | 4 |
| `CatalogueModelTests` | Unit | 16 |
| `OfferComparisonTests` | Unit | 3 |
| `OfferFieldReadingsTests` | Unit | 5 |
| `ProductIdentityTests` | Unit | 3 |

### SP-005 - Direct input and file import

| Test file | Project | Cases |
|---|---|---|
| `PdfWorkerBoundaryTests` | Architecture | 3 |
| `ImportDatabaseTests` | Database | 5 |
| `ImportReaderTests` | Documents | 13 |
| `PdfWorkerTests` | Documents | 4 |
| `ScannedPdfTests` | Documents | 1 |
| `ImportFileKindTests` | Unit | 7 |
| `ImportMappingTests` | Unit | 6 |
| `ImportServiceTests` | Unit | 21 |
| `ImportUploadLimitTests` | Unit | 7 |
| `ImportValidatorTests` | Unit | 13 |

### SP-006 - Source acquisition and lifecycle

| Test file | Project | Cases |
|---|---|---|
| `ChannelReadingTests` | Sources | 4 |
| `ChannelRefreshTests` | Sources | 3 |
| `CustomStoreJsonLdTests` | Sources | 8 |
| `PlatformDetectionTests` | Sources | 3 |
| `StoreAdapterPageWalks` | Sources | 3 |
| `StorePaginationTests` | Sources | 16 |
| `TelegramPreviewParserTests` | Sources | 3 |
| `TelegramReadNoticeTests` | Sources | 3 |
| `ChannelFailureReasonTests` | Unit | 2 |
| `ChannelHandleTests` | Unit | 2 |
| `PartialChannelReadTests` | Unit | 2 |
| `PostKindTests` | Unit | 1 |
| `PostRunGrouperTests` | Unit | 6 |
| `PostTextParserTests` | Unit | 12 |
| `UnsupportedPlatformTests` | Unit | 1 |
| `WithdrawnPostsTests` | Unit | 6 |

### SP-007 - Automated extraction and image logic

| Test file | Project | Cases |
|---|---|---|
| `PictureReuseTests` | Database | 2 |
| `ProductPictureReaderTests` | Database | 4 |
| `FallbackPackCoverageTests` | Sources | 2 |
| `VisionAcceptanceFixtures` | Sources | 6 |
| `VisionFieldConfidenceTests` | Sources | 8 |
| `VisionGroupingFixtures` | Sources | 4 |
| `VisionPackBuilderTests` | Sources | 8 |
| `VisionReaderChainTests` | Sources | 9 |
| `VisionReaderTests` | Sources | 9 |
| `KeepProductPicturesTests` | Unit | 5 |
| `OcrBenchmarkTests` | Unit | 9 |
| `OcrProbeTests` | Unit | 2 |
| `PackCoverageTextTests` | Unit | 3 |
| `PictureChangeTests` | Unit | 6 |
| `PictureFetchTests` | Unit | 5 |
| `PicturePriceTests` | Unit | 7 |

### SP-008 - Configurable providers and budget

| Test file | Project | Cases |
|---|---|---|
| `ProviderUsageDatabaseTests` | Database | 2 |
| `ModelConfirmationTests` | Sources | 6 |
| `ProviderKeyRotationTests` | Sources | 2 |
| `ProviderModelCatalogueTests` | Sources | 6 |
| `ProviderBudgetRestartTests` | Unit | 5 |
| `ProviderBudgetTests` | Unit | 7 |
| `VisionOptionsBindingTests` | Unit | 3 |

### SP-009 - Automated quality, dedup and exception workflow

| Test file | Project | Cases |
|---|---|---|
| `OperatorLedgerDatabaseTests` | Database | 2 |
| `EmptyIdentityBuildTests` | Sources | 1 |
| `PackQualityBenchmarkTests` | Sources | 3 |
| `DuplicateClustererTests` | Unit | 7 |
| `OperatorWorkflowTests` | Unit | 8 |
| `PackQualityReportTests` | Unit | 5 |
| `QualityQueueTests` | Unit | 8 |

### SP-010 - Durable jobs, structured cache and freshness

| Test file | Project | Cases |
|---|---|---|
| `BuildProgressAcrossARestartTests` | Database | 4 |
| `ContentCacheDatabaseTests` | Database | 8 |
| `JobQueueDatabaseTests` | Database | 10 |
| `PersistedStateDatabaseTests` | Database | 3 |
| `RefreshPassTests` | Sources | 17 |
| `RefreshTargetListTests` | Sources | 7 |
| `BuildJobStateTests` | Unit | 4 |
| `BuildJobsTests` | Unit | 2 |
| `BuildProgressTests` | Unit | 4 |
| `BuildWorkerTests` | Unit | 6 |
| `CacheKeyTests` | Unit | 6 |
| `FreshnessTests` | Unit | 5 |
| `ReadingCacheTests` | Unit | 5 |
| `RefreshOptionsBindingTests` | Unit | 3 |
| `RefreshPlanTests` | Unit | 6 |
| `RefreshPolicyTests` | Unit | 8 |
| `RefreshRunnerTests` | Unit | 4 |
| `RefreshSettingsTests` | Unit | 6 |
| `RefreshWorkTests` | Unit | 8 |
| `SingleFlightTests` | Unit | 4 |
| `SourceRefreshTests` | Unit | 7 |
| `SupplierCacheHoursTests` | Unit | 4 |

### SP-011 - Results, scoped filters, comparison and media

| Test file | Project | Cases |
|---|---|---|
| `ShellCoverageTests` | Architecture | 5 |
| `RtlLayoutTests` | Documents | 5 |
| `FontSafeTests` | Unit | 5 |
| `RequestEnumTests` | Unit | 4 |

### SP-012 - Export, bundles, absolute dates and anti-bulk limits

| Test file | Project | Cases |
|---|---|---|
| `AccountUsageStoreTests` | Database | 4 |
| `ArchiveLimitRouteTests` | Database | 5 |
| `PackFileFactsTests` | Database | 2 |
| `PackManifestRouteTests` | Database | 4 |
| `SourceCeilingRouteTests` | Database | 3 |
| `PackWriterTests` | Documents | 14 |
| `PublishedPackageTests` | Documents | 11 |
| `XlsxPackWriterTests` | Documents | 6 |
| `AccountQuotasTests` | Unit | 4 |
| `ExportDatesTests` | Unit | 9 |
| `PackArchiveTests` | Unit | 2 |
| `PackCacheListTests` | Unit | 2 |
| `PackFileNameTests` | Unit | 2 |
| `PackLimitsTests` | Unit | 2 |
| `PackManifestTests` | Unit | 5 |
| `PackPlanProviderTests` | Unit | 3 |
| `StorePackCoverageTests` | Unit | 1 |

### SP-013 - Minimal operator console and sale presentation

| Test file | Project | Cases |
|---|---|---|
| `PackageDraftDatabaseTests` | Database | 9 |
| `PublicationRouteTests` | Database | 6 |
| `PublicationStoreTests` | Database | 4 |
| `PackageFormatTests` | Unit | 13 |
| `PublicationTests` | Unit | 4 |
| `RouteShapeTests` | Unit | 16 |

### SP-014 - One-off pilot order and controlled delivery

| Test file | Project | Cases |
|---|---|---|
| `PilotOrderRouteTests` | Database | 11 |
| `PilotOrderStoreInMemoryTests` | Database | 4 |
| `PilotOrderStoreTests` | Database | 9 |
| `PilotOrderTests` | Unit | 19 |
| `PilotSettingsTests` | Unit | 6 |

### SP-015 - Release candidate and acceptance evidence

| Test file | Project | Cases |
|---|---|---|
| `EvidenceCountTests` | Architecture | 3 |
| `LayeringTests` | Architecture | 8 |
| `MigrationParityTests` | Architecture | 2 |
| `PilotTrialTests` | Database | 3 |
| `PilotTrialArtefactsTests` | Documents | 1 |

### SP-017 - Capacity and cost

| Test file | Project | Cases |
|---|---|---|
| `PilotCapacityTests` | Documents | 1 |

## Files no milestone index claims

These carry cases and sit in no group above, either because they belong to work this map does not cover or because they are helpers
with cases of their own:

- `OfferPictureRouteTests` (Database, 1)
- `StoreHttpCredentialTests` (Unit, 2)
- `TrialCounterTests` (Unit, 4)

## What this map does not prove

- **That a test proves the clause it sits beside.** The index is by name and by the evidence file that cites the file. A row says a
  file exists and runs; the milestone's evidence file says what it proves.
- **That a green suite is a correct product.** These are the tests that exist. What no test covers is in the ledger's missing column,
  milestone by milestone, and that column is the more useful half of this record.
- **Anything about a paid provider.** No case makes a real paid call; the provider cases use fakes and a budget rule.
- **A real screen reader, a real phone, or a real merchant's file.** The accessibility pass, the capture sweep and the trial each say
  what they covered and what they did not, in their own files.

## Scripts a document invokes directly

A command written in a document has to work when a reader copies it. Three scripts are invoked directly rather than through an
interpreter, and each is executable in git rather than only in somebody's working tree: `tools/test-inventory.sh` and
`tools/capture-counts.sh` at 100755, `tools/check-evidence-counts.sh` already at 100755. The check is `git ls-tree -r HEAD tools`, which
reports the mode the commit carries - a `chmod +x` in a working tree does not travel with the commit, and a document that tells a reader
to run a script that answers "permission denied" is worse than one that says nothing. The scripts under `tools/a11y/`, `tools/e2e/` and
`tools/capture/` stay 100644 on purpose: every document invokes those through `node`, so their mode is not part of the instruction.

## Reproducing it

```
./tools/test-inventory.sh --totals   # one line per project
./tools/test-inventory.sh            # the table above
dotnet test SanfBox.slnx -c Release -- --ignore-exit-code 8   # the totals, on a machine with no engine
```
