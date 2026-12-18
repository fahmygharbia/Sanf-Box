# What this branch does that an agent in a chat cannot

Written on request, on 18 December, while the product's reason to exist was being questioned. The question is narrow on purpose: not "is this
useful" and not "would a merchant pay", but what here is *impossible* from inside a chat with an agent that has tools.

The honest headline: very little of it is impossible, and the part that is impossible is not where most of the work went.

## The three things that are genuinely out of reach in a chat

**1. A page that someone who has no chat with anyone can open.** The buyer's page and the order page are addresses a stranger opens with a
token. There is no conversation to put them in, no account, no assistant on the other end. An agent in a chat cannot hand a merchant's customer
a link that works when the agent is not running.

**2. Work that happens while nobody is talking.** The job queue, the leases, the retries: a file is imported at 03:00 because a merchant
uploaded it before bed. A chat agent exists only while someone is in the conversation. This is real, and it is also the least differentiated
part of the product - a cron job and a worker is a thing every backend has had for twenty years.

**3. Limits that hold when nobody can be persuaded.** An account's attempt allowance, who may read which run, what an admin route requires.
An agent can be argued out of a limit, talked past it, or simply believe a claim of authority. Code cannot. This is the strongest of the
three, and it is a property of a server, not of this branch's ideas.

## What is not a moat, said plainly

- **The Arabic document output.** Making an XLSX print right-to-left with the right column widths took more iterations than any other single
  thing in this program, and an agent with a library can do it too - it will just pay the same cost every time it does. Cost is not a moat.
- **The record.** Keeping a merchant's own records is not a reason for this to exist; a merchant can keep their own records, and the argument
  that they would rather not is a convenience argument, not a capability one.
- **The catalogue, the suppliers, the orders screens.** Every one of them is a table over a database. An agent in a chat with the same
  database could answer the same questions, more slowly and without a layout.

## What the branch actually has, if the question is "why this and not a chat"

Three things that are cheap to state and expensive to be wrong about: a place where work runs without the owner present, surfaces that people
who are not the owner open, and limits the system enforces rather than the agent honouring. None of those is an idea this branch invented.
All of them are what a server is for. If Sanf Box has a reason to exist, it is that it is a server with a merchant's workflow in it, and the
case for it has to be made on the workflow - not on the doing, which is no longer scarce.
