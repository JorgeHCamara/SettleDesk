# SettleDesk in 90 seconds

A script for showing SettleDesk in an interview or a recording. The left column is what to
do, the right column is what to say. All data is invented.

**The 90 seconds are the talking time.** The wall clock is longer, because two things in
the demo take real time by design: a poison message is delivered three times, 65 seconds
apart, before it is dead-lettered (a little over three minutes), and the alert waits five
minutes before it fires. So the demo has two takes with a pause between them. In a
recording, cut the pause. Live, fill it with the dockage scenario at the end of this page.

## Before you start

1. Start from a clean stack and wait until it is green:

   ```sh
   make reset        # or: docker compose down -v && docker compose up --build -d
   make lab-status   # every queue at 0, nothing switched on
   ```

2. Open three browser tabs:
   - the app at <http://localhost>, signed in as Priya (`priya@northshore.test`),
   - a private window with the app signed in as Ana (`ana@settledesk.test`), on **Operator console**,
   - Grafana at <http://localhost:3000> on **Ingest pipeline**, time range "Last 15 minutes", refresh 5 s.
3. Have `samples/documents` open in a file window, and a terminal in the repository root.
4. Upload the three sample documents once as a warm-up and run `make reset` again if you
   want the first upload of the demo to be fast: the first invocation of each function
   after a start is slow.

The password of every demo user is `SettleDesk-Demo-2026!`.

## Take 1: green, upload, trace, break it (50 seconds)

| Time | Do | Say |
| --- | --- | --- |
| 0:00 | Grafana, **Ingest pipeline**. Point at the dead-letter panel at 0 and the alert list with nothing firing. | "This is SettleDesk, a settlement desk for trade documents. It starts green: queues empty, no alert firing." |
| 0:10 | App tab as Priya, **Upload**. Drop `bill-of-lading-BL-20417.pdf`, `commercial-invoice-INV-8841.pdf` and `packing-list-PL-5530.pdf`, type `CTR-1042`, choose **Upload 3 documents**. | "A broker uploads the documents of a canola shipment from Moose Jaw to Vancouver. Each file goes to S3, and S3 feeds a queue." |
| 0:20 | Watch the three rows go **Received**, **Extracted**, **Completed**. | "A Lambda function extracts the fields, a second one matches the invoice against the contract and the delivery. The page follows the ledger in DynamoDB." |
| 0:28 | Choose **Review** on the invoice. Show the fields (INV-8841, CAD 288,000.00, 400 tonnes) and the attempts. Copy the document id. | "One document, end to end: every attempt of every stage is recorded with its delivery number." |
| 0:36 | Grafana, **Pipeline warnings and errors**, **All logs for this document**; or Explore with `{service=~".+"} \| documentId="<id>"`. | "The same id is on every log line of the API and both workers, so one query shows its whole path." |
| 0:44 | Terminal: `make lab-poison`. | "Now I break it on purpose: a corrupt PDF. The extract function will fail it three times, and SQS will move it to the dead-letter queue." |

**Pause, about 9 minutes.** `make lab-status` shows the message reach `ingest-dlq` a
little over three minutes after the upload (three deliveries, one visibility timeout of
65 s after each). Five minutes later `ingest-dlq-not-empty` fires in Grafana (Alerting,
folder SettleDesk). `lambda-error-rate-high` fires as well, and earlier: for a few minutes
the only deliveries of the extract stage are the three failures. That is correct, and
RB-001 sends you to the same place.

## Take 2: the alert, the runbook, the redrive (40 seconds)

| Time | Do | Say |
| --- | --- | --- |
| 0:50 | Grafana, Alerting: `ingest-dlq-not-empty` is **Firing**. Follow its runbook link to `docs/runbooks/RB-002-ingest-dlq-not-empty.md`. | "Five minutes with a message in the dead-letter queue and the alert fires. Every alert links to its runbook." |
| 0:58 | Runbook, **Classification**. Then Ana's tab, **Operator console**: the row in `ingest-dlq` with its last error, `DocumentUnreadableException`. | "The runbook says: read the last error first. The same error on everything means the system failed and a redrive will work. An error that names the document means the document is bad." |
| 1:06 | Choose **Redrive ingest-dlq**, type `REDRIVE`, choose **Redrive now**. Point at the run id. | "A redrive sends the messages back through the same pipeline. It asks for a typed confirmation and carries an idempotency key, so a double click cannot run it twice, and each stage claims its own key, so no invoice can be created twice." |
| 1:16 | On the document's row choose **Quarantine**, give the reason "Corrupt PDF, ask the broker for a readable copy" and choose **Quarantine now**. | "This document is really corrupt, so it comes back after three more attempts. That is the classification doing its work. The fix for a bad document is quarantine: the file is set aside and kept, and the queue is clean." |
| 1:24 | `make lab-status`: every queue at 0. Grafana: the alert returns to Normal at the next evaluation. | "Green again. What I wanted to show is not the happy path. It is that the failure was visible, had a procedure, and the procedure was safe to repeat." |

After a redrive the row leaves the console until the message has failed three more times
and returned (a little over three minutes), and **Quarantine** is on that row. So in a
live demo either pause again between 1:06 and 1:16, or open the redrive confirmation,
explain it, choose **Cancel**, and quarantine straight away.

The times above are for the committed defaults (extract function timeout 10 s, visibility
timeout 65 s). The rehearsal recorded in [PROGRESS.md](PROGRESS.md) ran with a 30 s
function timeout, which makes each wait three times as long.

## For the pause: the dockage scenario (about 60 seconds)

| Do | Say |
| --- | --- |
| Sign in as Sofia (`sofia@harbourandgrain.test`), **Deliveries**. For CTR-1042 keep 400 tonnes and grade No. 1 Canada, set **Dockage percent** to 2.5, choose **Confirm**. | "The terminal confirms the unload. The contract is for No. 1 Canada canola with a dockage allowance of 1 percent. The cars unloaded with 2.5." |
| Sign in as Marcus (`marcus@settledesk.test`), **Settlement desk**. INV-8841 is **Held** with a **Quality adjustment**, CAD -10.80 per tonne. | "The invoice that had matched is now held. The 1.5 points above the allowance take 1.5 percent off the price: CAD 10.80 per tonne, CAD 4,320 on this invoice. The system computes it and a person decides." |
| Type a note such as "Credit note CN-305 for CAD 4,320.00 agreed with Wascana Plains", **Resolve**, then **Release INV-8841**. | "The analyst resolves it with a note and releases the invoice. The release writes the settlement line and the audit entry in one SQL transaction. That is why money lives in a relational database and the pipeline state lives in DynamoDB." |

## If someone asks

- **Why not just retry forever?** A poison message would block the ones behind it. Three
  deliveries, then the dead-letter queue, and partial batch responses so one bad document
  does not fail its batch.
- **What does it cost?** Nothing while idle: no load balancer, no NAT gateway, no instance.
  The estimate is in [cost.md](cost.md).
- **Is it deployed?** The Terraform validates and plans in CI on every pull request. No
  `terraform apply` has been run; that is listed as not verified in [PROGRESS.md](PROGRESS.md).
- **Where is the AI?** One step: structured field extraction behind `IDocumentExtractor`,
  with a deterministic parser by default and Claude Haiku behind a setting. Its output goes
  through the same validator either way.
