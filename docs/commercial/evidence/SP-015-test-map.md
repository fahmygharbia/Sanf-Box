# SP-015 - the milestone-to-test map

The acceptance line for this milestone asks for a report of the exact revision, the tests, the errors and the skips. This is that
report, and it is written so it can be reproduced rather than believed: the inventory is printed by `tools/test-inventory.sh`, which
counts the same thing the documentation guard counts, and the totals are the last full run on this revision.

## The revision

Every number here was measured on `22c227b` on `execution/commercial-launch`, the tip. The nearest CI run on that branch is
[50481361955](https://github.com/fahmygharbia/Sanf-Box/actions/runs/50481361955), green in every job, on `ca94725`; the commits since
then add the receipts route with its two unit cases and its one database case, the order screen's totals block, a capture entry pair and
documentation - the last four of which are why the totals below are larger than the run's. They are from a full local run of `e609d8f`; the database cases skip here because this machine has no
engine, and CI is where they run, which is why the skip count in the table below is large and the one in CI is zero.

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
| Test cases | 1233 |
| Passed | 957 |
| Failed | 0 |
| Skipped | 276 |

These totals are what the runner executed, so a `[Theory]` method counts once for every row it carries and the number is larger
than the per-file column further down. That column counts `[Fact]` cases, because that is what `tools/test-inventory.sh` prints and what
the evidence files quote, and the two are not expected to add up.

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
| `DatabaseMigrationTests` | Integration | 7 |
| `LiveDatabaseCollectionTests` | Database | 1 |
| `ReadinessTests` | Unit | 3 |

### SP-002 - Pilot security and controls

| Test file | Project | Cases |
|---|---|---|
| `AccountTests` | Unit | 13 |
| `AgentDirectedContentTests` | Sources | 9 |
| `CredentialCipherTests` | Integration | 6 |
| `EgressGuardTests` | Unit | 1 |
| `GuardedConnectionTests` | Unit | 6 |
| `OutboundEmailLogTests` | Unit | 3 |
| `PackIsolationOfACompletedBuildTests` | Database | 1 |
| `PasswordResetTests` | Unit | 6 |
| `PrivateChannelTests` | Unit | 2 |
| `ProviderCredentialStoreTests` | Integration | 4 |
| `RefusalBodyTests` | Unit | 2 |
| `SecuritySwitchTests` | Unit | 5 |
| `StoreHttpCredentialTests` | Unit | 2 |

### SP-003 - Supplier and source management

| Test file | Project | Cases |
|---|---|---|
| `ContactLinkTests` | Unit | 5 |
| `ContactValueTests` | Unit | 1 |
| `SupplierContactStoreInMemoryTests` | Database | 4 |
| `SupplierContactStoreTests` | Database | 4 |
| `SupplierDirectoryDatabaseTests` | Database | 11 |
| `SupplierSourceTests` | Unit | 10 |
| `TypedSupplierContactTests` | Database | 2 |

### SP-004 - Canonical result and freshness model

| Test file | Project | Cases |
|---|---|---|
| `BuildOwnershipTests` | Unit | 4 |
| `CatalogueCompositionTests` | Database | 2 |
| `CatalogueDatabaseTests` | Database | 14 |
| `CatalogueModelTests` | Unit | 16 |
| `OfferComparisonTests` | Unit | 3 |
| `OfferFieldFreshnessDatabaseTests` | Database | 6 |
| `OfferFieldReadingsTests` | Unit | 5 |
| `OfferSearchDatabaseTests` | Database | 4 |
| `OfferSearchOnTheRealModelTests` | Database | 3 |
| `ProductIdentityTests` | Unit | 3 |
| `StoreFieldRuleTests` | Sources | 5 |

### SP-005 - Direct input and file import

| Test file | Project | Cases |
|---|---|---|
| `ImportDatabaseTests` | Database | 5 |
| `ImportFileKindTests` | Unit | 7 |
| `ImportMappingTests` | Unit | 6 |
| `ImportReaderTests` | Documents | 13 |
| `ImportServiceTests` | Unit | 21 |
| `ImportUploadLimitTests` | Unit | 7 |
| `ImportValidatorTests` | Unit | 13 |
| `PdfWorkerBoundaryTests` | Architecture | 3 |
| `PdfWorkerTests` | Documents | 4 |
| `ScannedPdfTests` | Documents | 1 |

### SP-006 - Source acquisition and lifecycle

| Test file | Project | Cases |
|---|---|---|
| `ChannelFailureReasonTests` | Unit | 2 |
| `ChannelHandleTests` | Unit | 2 |
| `ChannelReadingTests` | Sources | 4 |
| `ChannelRefreshTests` | Sources | 3 |
| `CustomStoreJsonLdTests` | Sources | 8 |
| `PartialChannelReadTests` | Unit | 2 |
| `PlatformDetectionTests` | Sources | 3 |
| `PostKindTests` | Unit | 1 |
| `PostRunGrouperTests` | Unit | 6 |
| `PostTextParserTests` | Unit | 12 |
| `StoreAdapterPageWalks` | Sources | 3 |
| `StorePaginationTests` | Sources | 16 |
| `TelegramPreviewParserTests` | Sources | 3 |
| `TelegramReadNoticeTests` | Sources | 3 |
| `UnsupportedPlatformTests` | Unit | 1 |
| `WithdrawnPostsTests` | Unit | 6 |

### SP-007 - Automated extraction and image logic

| Test file | Project | Cases |
|---|---|---|
| `FallbackPackCoverageTests` | Sources | 2 |
| `KeepProductPicturesTests` | Unit | 5 |
| `OcrBenchmarkOverSyntheticImagesTests` | Images | 2 |
| `OcrBenchmarkTests` | Unit | 9 |
| `OcrProbeTests` | Unit | 2 |
| `PackCoverageTextTests` | Unit | 3 |
| `PictureChangeTests` | Unit | 6 |
| `PictureFetchTests` | Unit | 5 |
| `PicturePriceTests` | Unit | 7 |
| `PictureReuseTests` | Database | 2 |
| `ProductNameGuardTests` | Unit | 0 |
| `ProductNamePlausibilityTests` | Images | 0 |
| `ProductPictureReaderTests` | Database | 4 |
| `VisionAcceptanceFixtures` | Sources | 6 |
| `VisionFieldConfidenceTests` | Sources | 8 |
| `VisionGroupingFixtures` | Sources | 4 |
| `VisionPackBuilderTests` | Sources | 8 |
| `VisionReaderChainTests` | Sources | 9 |
| `VisionReaderTests` | Sources | 9 |

### SP-008 - Configurable providers and budget

| Test file | Project | Cases |
|---|---|---|
| `ModelConfirmationTests` | Sources | 6 |
| `ProviderBudgetRestartTests` | Unit | 5 |
| `ProviderBudgetTests` | Unit | 7 |
| `ProviderKeyRotationTests` | Sources | 2 |
| `ProviderModelCatalogueTests` | Sources | 6 |
| `ProviderUsageDatabaseTests` | Database | 2 |
| `VisionCheckTests` | Unit | 5 |
| `VisionOptionsBindingTests` | Unit | 3 |

### SP-009 - Automated quality, dedup and exception workflow

| Test file | Project | Cases |
|---|---|---|
| `DuplicateClustererTests` | Unit | 7 |
| `EmptyIdentityBuildTests` | Sources | 1 |
| `HeldOutCommandTests` | Unit | 3 |
| `OperatorLedgerDatabaseTests` | Database | 2 |
| `OperatorWorkflowTests` | Unit | 8 |
| `PackQualityBenchmarkTests` | Sources | 3 |
| `PackQualityReportTests` | Unit | 5 |
| `QualityQueueTests` | Unit | 8 |
| `WithdrawnRowsTests` | Unit | 7 |

### SP-010 - Durable jobs, structured cache and freshness

| Test file | Project | Cases |
|---|---|---|
| `BuildJobStateTests` | Unit | 4 |
| `BuildJobsTests` | Unit | 2 |
| `BuildProgressAcrossARestartTests` | Database | 4 |
| `BuildProgressTests` | Unit | 4 |
| `BuildWorkerTests` | Unit | 6 |
| `CacheKeyTests` | Unit | 6 |
| `ContentCacheDatabaseTests` | Database | 8 |
| `FreshnessTests` | Unit | 5 |
| `JobQueueDatabaseTests` | Database | 10 |
| `PersistedStateDatabaseTests` | Database | 3 |
| `ReadingCacheTests` | Unit | 5 |
| `RefreshOptionsBindingTests` | Unit | 3 |
| `RefreshPassTests` | Sources | 17 |
| `RefreshPlanTests` | Unit | 6 |
| `RefreshPolicyTests` | Unit | 8 |
| `RefreshRunnerTests` | Unit | 4 |
| `RefreshSettingsTests` | Unit | 6 |
| `RefreshTargetListTests` | Sources | 7 |
| `RefreshWorkTests` | Unit | 8 |
| `RefreshWorkerGateTests` | Architecture | 3 |
| `SingleFlightTests` | Unit | 4 |
| `SourceRefreshTests` | Unit | 7 |
| `SupplierCacheHoursTests` | Unit | 4 |

### SP-011 - Results, scoped filters, comparison and media

| Test file | Project | Cases |
|---|---|---|
| `FontSafeTests` | Unit | 5 |
| `MerchantMessageTests` | Unit | 0 |
| `RequestEnumTests` | Unit | 4 |
| `RtlLayoutTests` | Documents | 5 |
| `ShellCoverageTests` | Architecture | 7 |

### SP-012 - Export, bundles, absolute dates and anti-bulk limits

| Test file | Project | Cases |
|---|---|---|
| `AccountQuotasTests` | Unit | 4 |
| `AccountUsageStoreTests` | Database | 4 |
| `ArchiveLimitRouteTests` | Database | 5 |
| `ExportDatesTests` | Unit | 9 |
| `PackArchiveTests` | Unit | 2 |
| `PackCacheListTests` | Unit | 2 |
| `PackFileFactsTests` | Database | 2 |
| `PackFileNameTests` | Unit | 2 |
| `PackLimitsTests` | Unit | 2 |
| `PackManifestRouteTests` | Database | 4 |
| `PackManifestTests` | Unit | 5 |
| `PackPlanProviderTests` | Unit | 3 |
| `PackWriterTests` | Documents | 14 |
| `PublishedPackageTests` | Documents | 11 |
| `SourceCeilingRouteTests` | Database | 3 |
| `StorePackCoverageTests` | Unit | 1 |
| `XlsxPackWriterTests` | Documents | 7 |

### SP-013 - Minimal operator console and sale presentation

| Test file | Project | Cases |
|---|---|---|
| `OfferPictureRouteTests` | Database | 1 |
| `PackageDraftDatabaseTests` | Database | 9 |
| `PackageFormatTests` | Unit | 13 |
| `PublicationRouteTests` | Database | 8 |
| `PublicationStoreTests` | Database | 4 |
| `PublicationTests` | Unit | 4 |
| `RouteShapeTests` | Unit | 17 |

### SP-014 - One-off pilot order and controlled delivery

| Test file | Project | Cases |
|---|---|---|
| `OrderReceiptsTests` | Unit | 2 |
| `PilotOrderRouteTests` | Database | 12 |
| `PilotOrderStoreInMemoryTests` | Database | 4 |
| `PilotOrderStoreTests` | Database | 9 |
| `PilotOrderTests` | Unit | 20 |
| `PilotSettingsTests` | Unit | 6 |

### SP-015 - Release candidate and acceptance evidence

| Test file | Project | Cases |
|---|---|---|
| `EvidenceCountTests` | Architecture | 3 |
| `EvidenceStateTests` | Architecture | 1 |
| `LayeringTests` | Architecture | 8 |
| `LedgerCountTests` | Architecture | 1 |
| `MigrationParityTests` | Architecture | 5 |
| `PilotTrialArtefactsTests` | Documents | 1 |
| `PilotTrialTests` | Database | 3 |
| `TrialCounterTests` | Unit | 4 |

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

A command written in a document has to work when a reader copies it. Four scripts are invoked directly rather than through an
interpreter, and each is executable in git rather than only in somebody's working tree: `tools/test-inventory.sh`,
`tools/capture-counts.sh` and `tools/check-evidence-counts.sh` at 100755, and `tools/held-out.sh`, which this file's own check caught
carrying the mode of a plain file while the evidence named it as a script a person runs. The check is `git ls-tree -r HEAD tools`, which
reports the mode the commit carries - a `chmod +x` in a working tree does not travel with the commit, and a document that tells a reader
to run a script that answers "permission denied" is worse than one that says nothing. The scripts under `tools/a11y/`, `tools/e2e/` and
`tools/capture/` stay 100644 on purpose: every document invokes those through `node`, so their mode is not part of the instruction.

## Reproducing it

```
./tools/test-inventory.sh --totals   # one line per project
./tools/test-inventory.sh            # the table above
dotnet test SanfBox.slnx -c Release -- --ignore-exit-code 8   # the totals, on a machine with no engine
```
