# SP-015 - the architecture guards, read one at a time

The architecture suite is the only place a rule about the shape of this repository is checked, and a guard that cannot see
what it guards is worse than no guard: it reports a green build about a fact nobody holds. This file reads each guard and
answers the same three questions - what does it claim, what does it actually read, and would it fail if that thing were
wrong - and records the mutation that proved the answer. Where a guard is sound it is written down as sound rather than
changed for the sake of a change.

Case counts are each file's own `[Fact]` count, printed by `tools/test-inventory.sh`, not counted by eye.

## ShellCoverageTests, seven cases

### What it claims

Every screen belongs to exactly one of the three surfaces, every shell has screens in it, the empty path belongs to one
shell that has a screen for it, no shell's navigation offers another shell's screens or a path that is not a screen, and
the capture job opens every screen.

### What it read before this pass

Four holes, each one a claim that was true of the file as written and would not have been true of a file that broke it:

1. A screen written with `component:` instead of `loadComponent:` was classified as a shell parent and then skipped by
   every check below it: it never had to carry a shell and never had to appear in the capture list. Worse, it reset the
   parent for every route after it, so a screen below it was attributed to the wrong shell.
2. The shell a screen belongs to was read from the screen's own `data: { shell }` label and never from the block it is
   nested in. The label and the structure are two facts, and only the label was checked: a screen copied into another
   shell's children and left with its old label passed everything.
3. The capture list was checked one way only. A screen missing from it failed, but an entry for a path the router no
   longer has passed - and that entry follows the `**` redirect to `/`, so the job photographs the wrong screen while
   passing every check it makes about the picture (an outlet with text in it, images that loaded, no sideways scroll).
4. The navigation guard read each item's `path` and ignored its `matches`, which is the field `activePath` uses to decide
   which item is lit. A match pointing at a path with no screen, and a link whose own path is missing from its own
   matches, both passed.

### What it reads now

What a route *is* comes from its shape: a route that declares `children:` mounts a shell, a route that names a component
is a screen, a route that only redirects is neither, and any other shape fails as one this suite cannot classify. Each
screen is then held against the shell it is nested under, not the one it claims. The capture list is read in both
directions, with the query string dropped because a query is a state of a screen rather than another screen. The
navigation guard reads the path and the matches, and both are held against the screens that exist.

### The mutations that prove it

Each mutation was made in the router, the capture script or the navigation file, the named check was run, and the file was
reverted. Every one failed, and failed naming the thing it was given:

| Mutation | Check | What it said |
|---|---|---|
| A screen added as `{ path: 'probe', component: ProbePage }` with no shell label | `EveryRouteBelongsToExactlyOneShell` | routes that belong to no shell: /probe |
| An admin screen's label changed from `admin` to `trader` | `EveryRouteBelongsToExactlyOneShell` | /admin/quality declares the trader shell but is nested under the admin shell |
| A capture added for `/admin/ghost` | `EveryCaptureIsAScreen` | captures of paths the router has no screen for: /admin/ghost |
| A nav item's match changed to `/admin/email/template-old` | `NoShellOffersAnotherShellsScreen` | navigation that lights on a path with no screen |
| A trader item's matches changed from `/results` to `/suppliers` | `NoShellOffersAnotherShellsScreen` | navigation items whose own path never lights them |
| A route added with no component, no children and no redirect | `EveryRouteIsAShellAScreenOrARedirect` | routes that are neither a shell, a screen nor a redirect |

### What is sound and left alone

The empty-path rule, the "no routes were found, so this check proved nothing" assertion on every check that reads a
list, and the two-way shell claim. A route that pulled in a second router file with `loadChildren` would be an
unrecognised shape and fail rather than slip through; there is one router file and this suite reads it by name.

### What this does not cover

Nothing here says a screen *works*: the capture job proves a picture exists and that its outlet drew something, and the
browser walks prove a journey. A screen can belong to the right shell, be photographed, and still be wrong - that is what
the reads in `evidence/SP-015-captures.md` are for.
