# SP-017: the bounded capacity and cost test

A pack of a stated size, built through the same writer the product uses, timed and measured. The input is generated rather than scraped, so the
run needs no database, no network and no key, and anyone can repeat it.

The numbers below are one run on one machine, on 18 December 2026 at commit `cfe7c07` plus this test. They are a measurement, not a benchmark:
no warm-up rounds, no percentiles, no repeats. What that costs the claim is written at the end.

## The machine

One vCPU (Xeon Platinum 8375C at 2.9 GHz) and 1 GiB of RAM, which is the environment this work runs in. A deployment machine will be faster, and
the memory ceiling here is far lower than a server's, so the timings should be read as an upper bound and the memory as a lower bound on what a
build needs.

## The input

Rows are generated with the fields a real read fills: an Arabic name, a Latin code, a unit price, a carton price, twelve per carton, a status, and
one source post per row. Three sizes: 100, 1,000 and 5,000 rows. Each is written in all three formats and then zipped with its manifest.

Images are absent on purpose. A real pack carries them, and the writer embeds them, so the numbers here are the cost of the documents and the
archive without the pictures.

## The numbers

| Rows | DOCX | PDF | XLSX | ZIP + manifest | DOCX file | PDF file | XLSX file | ZIP file |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 100 | 343 ms | 378 ms | 92 ms | 6 ms | 16 KiB | 381 KiB | 8 KiB | 241 KiB |
| 1,000 | 763 ms | 1,271 ms | 110 ms | 44 ms | 133 KiB | 3,372 KiB | 52 KiB | 1,887 KiB |
| 5,000 | 4,689 ms | 5,778 ms | 208 ms | 224 ms | 654 KiB | 16,768 KiB | 248 KiB | 9,160 KiB |

Time is wall clock for that one file. File sizes are KiB, as the column headers say.

Two different memory numbers follow, and they answer different questions:

- **Allocation** is the cumulative bytes the garbage collector handed out while one format was written, measured with
  `GC.GetTotalAllocatedBytes(precise: true)` across that write. It says how much churn a build creates, not how much was resident at any moment: the
  collector reclaims most of it as the build runs, and the three formats' figures are not simultaneous.
- **Peak working set** is the largest the whole process got, including the runtime, the loaded assemblies and everything live, across a run that
  built every size in every format. **636 MiB.** That is the number to compare with a machine's RAM.

Allocation per format, in MiB - the churn one write of that format caused, not memory held at the same time as the others:

| Rows | DOCX | PDF | XLSX |
| --- | --- | --- | --- |
| 100 | 12.0 MiB | 16.6 MiB | 2.2 MiB |
| 1,000 | 101.2 MiB | 31.7 MiB | 15.1 MiB |
| 5,000 | 482.4 MiB | 184.3 MiB | 60.6 MiB |

## What the numbers say

**The workbook is nearly free and the documents are not.** XLSX takes 208 ms and 61 MiB for 5,000 rows, while DOCX takes 4.7 s and 482 MiB. If a
build feels slow to a merchant, the workbook is not the reason.

**DOCX scales worse than the row count.** Five times the rows from 1,000 to 5,000 is six times the time and nearly five times the allocation, with a
constant that is already 343 ms at 100 rows. The per-row cost is the paragraph layout, and it is the format's, not the pack's.

**PDF is the largest artefact by a wide margin.** 16,768 KiB (16.4 MiB) at 5,000 rows against 654 KiB (0.64 MiB) for the DOCX and 248 KiB for the
workbook. A pack of that size is a download somebody waits on.

**The archive is cheap.** Zipping 5,000 rows of all three formats takes 224 ms and produces 9.2 MiB, which is most of the PDF.

**Memory, not time, is the constraint.** Writing 5,000 rows churned 482 MiB through the collector on the DOCX path alone, and the process's peak
working set was 636 MiB. The settings screen allows up to 16 parallel builds; sixteen of these at that size would need several gigabytes of resident
memory, and one of them already takes most of this box.

## Where it stops being acceptable

- **One build of 5,000 rows on a 1 GiB machine** peaked at 636 MiB of working set: it fits, and nothing else of that size runs beside it. Two
  concurrent builds at that size are not measured, and on this box there is no room for them.
- **The lever is the row quota, not the format.** A merchant who needs 5,000 rows gets a 16.4 MiB PDF and about eleven seconds of work; a merchant
  who needs 1,000 gets 3.3 MiB and 2.4 seconds. The quota per account is what decides which of those two a build is.
- **`parallelBuilds` needs to be read against the machine, not the queue.** The setting allows 16. The number that matters is concurrent builds
  times the peak working set of the largest allowed pack, against the RAM the deployment actually has - and this run measured one build, not two
  sharing a process or a box.

## What this does not cover

- **Images.** A real pack embeds product images; the writer's image path is not exercised here, so both time and memory are understated for a pack
  with pictures, possibly by a lot.
- **The database and the network.** Fetching sources, reading posts and storing the pack are outside this run. The trial covers them for three
  products; nobody has measured them at 5,000.
- **Concurrency.** One build at a time, in one process. Whether two builds share memory or fight for it is exactly the question the paragraph above
  needs an answer to, and it was not measured.
- **Repeats.** One run per size. A single number can be 20% off on a shared machine, and these numbers came from a shared one.

## Reproducing it

```
SANF_CAPACITY=1 dotnet test tests/SanfBox.Tests.Documents --filter "FullyQualifiedName~PilotCapacity"
```

Without `SANF_CAPACITY=1` the test skips and says why, the way the database tests do without a connection string. The table is written to
`/tmp/sanfbox-capacity/report.tsv` as well as the console, because a test runner swallows console output.
