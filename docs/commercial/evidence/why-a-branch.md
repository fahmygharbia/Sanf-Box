# What this branch offers that a chat with an agent does not

Written on 18 December while the product's reason to exist was being questioned, then rewritten after a review that found three overclaims in
the first version. The question it answers is not "what can an agent never do" - a tool-enabled agent with a deployed host can serve a page,
schedule work and enforce a rule. The question is what a merchant gets from a service that a conversation with an agent does not give them,
and whether that is worth a product.

## Three operational advantages, each stated as an advantage and not as an impossibility

**1. A buyer-facing surface the merchant owns and the agent's absence does not interrupt.** The buyer's page and the order page are addresses a
customer opens with a token. An agent with a host can serve exactly that. What a conversation does not give the merchant is a surface that
belongs to them: it keeps its address when the agent changes model, loses a session, is reconfigured or is switched off, and no customer ever
needs to be in a conversation with anyone to use it. The advantage is ownership and continuity, not capability.

**2. Unattended operation that the merchant can inspect.** Agents can schedule themselves now. The difference is where the work lives and who
can look at it: a queue with leases, retries and a record of what ran is part of the merchant's system, runs the same whether or not an agent
is configured that week, and shows its failures to the person who owns it. Scheduled agent work is still the agent's run, in the agent's
account, visible in the agent's transcript. That is a real difference in ownership and auditability, and it is a small one in engineering
terms - every backend has had a job queue for twenty years.

**3. Limits that do not depend on who is talking.** An account's attempt allowance, who may read which import, what an admin route requires:
these are checked in code, so they hold whatever a message says and whoever appears to be asking. The qualification matters: code resists
text, it does not guarantee correctness. A misconfigured check is misconfigured whether an agent or a person wrote it. The claim is only that
the check does not depend on the diligence or the persuadability of whoever is in the conversation.

## What is not an advantage, said plainly

- **The Arabic document output.** Making an XLSX print right-to-left with the right column widths took more iterations than anything else in
  this program, and an agent with a library does it too, paying the same cost each time. Cost is not a moat.
- **The record.** A merchant can keep their own records. The argument that they would rather not is a convenience argument.
- **Every table over the database.** An agent with the same database answers the same questions, more slowly and without a layout.

## The honest conclusion

All three advantages are things a normal server has always given, and a merchant could get them by paying for a server or by having an agent
build one. So the case for Sanf Box cannot be "the doing", which is no longer scarce, and it cannot be "an agent cannot do this", which is
false. It has to be that this particular workflow - a merchant's suppliers, stock, orders and buyer-facing pages, with limits and a record the
merchant owns - is worth operating as a service rather than assembling each time. If that workflow is thin, the product is a thin layer over
what an agent plus a host already provides, and it should stop. That is a judgement about the workflow, and nothing in this file settles it.
