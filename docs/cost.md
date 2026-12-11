# What SettleDesk costs in AWS

This page does the free-tier math for the deployment in `infra/aws`, at demo traffic.
The short answer: at the traffic assumed below, the bill should be a few cents a month.
A few items can grow without warning. They are listed under "Warnings".

Every number here was read on an official AWS page on 2026-12-10. The page is linked next
to the number. Numbers that could not be read that day are in the last section,
"Not verified". Nothing on this page is a guess presented as a fact.

Two limits of this page:

- AWS shows most price tables through a script. Where the table could not be read, the
  price comes from a worked example on the same page. Those examples use a US Region.
  Prices in `ca-central-1` can differ. See "Not verified".
- Nothing has been deployed yet. No real bill backs these numbers.

## Traffic assumptions (one month)

| What | Assumption |
| --- | --- |
| Demo sessions | 50 sessions, about 100 API calls each: 5,000 API requests |
| Web page loads | 500 loads, about 20 files and 2 MB each: 10,000 CloudFront requests for files, 1 GB out |
| Documents uploaded | 200 documents of about 200 KB: 40 MB stored |
| Worker runs | 200 extract runs and 200 match runs, plus retries: 600 invocations of about 5 s |
| Reconciliation | 30 nightly runs and 10 manual runs: 40 executions |
| Deploys | 10 deploys: 10 runs of the migrate function (about 60 s) and 10 cache invalidations |
| Alarm emails | Fewer than 50 |
| Function memory | 1,024 MB for every function (the C# .NET functions are set to that size) |

If your traffic is ten times higher, almost everything below still fits. The exceptions are
in "Warnings".

## Free-tier math per service

### Lambda (5 functions, function URL)

- Free every month: "one million requests and 400,000 GB-seconds".
  Source: https://aws.amazon.com/lambda/pricing/
- Requests: 5,000 API + 600 worker + 80 reconcile (two tasks per run) + 10 migrate = about 5,700.
  That is 0.6 % of the free requests.
- Compute at 1 GB: API 5,000 x 1 s = 5,000 GB-s. Workers 600 x 5 s = 3,000 GB-s.
  Reconcile 80 x 20 s = 1,600 GB-s. Migrate 10 x 60 s = 600 GB-s. Total about 10,200 GB-s.
  That is 2.6 % of the free 400,000 GB-s.
- Above the free tier the page's examples use $0.20 per million requests and
  $0.0000166667 per GB-second (x86, US example).
- Expected cost: $0.
- Reserved concurrency is free ("incurs no additional charges").
  Source: https://docs.aws.amazon.com/lambda/latest/dg/configuration-concurrency.html
  Provisioned concurrency costs money and is not used.

### CloudFront (1 distribution, 1 CloudFront Function)

- Pay-as-you-go, free every month: "1 TB of data transfer out to the internet",
  "10,000,000 HTTP or HTTPS Requests", "2,000,000 CloudFront Function invocations".
  Source: https://aws.amazon.com/cloudfront/pricing/pay-as-you-go/
- Use: 15,000 requests (10,000 files + 5,000 API), about 1 GB out, 10,000 function runs
  (the function runs on web requests only, not on `/api/*`).
- Invalidations: no charge "for the first 1,000 paths" each month, then $0.005 per path
  (same page). Ten deploys with one path (`/*`) each use 10.
- Expected cost: $0.

### S3 (documents bucket, web bucket)

- There is no monthly free storage allowance on the S3 pricing page today. New customers
  get credits instead ("up to $200 in AWS Free Tier credits").
  Source: https://aws.amazon.com/s3/pricing/
- Use: about 45 MB (40 MB of documents, 5 MB of web files) and a few thousand requests.
- Transfer from S3 to CloudFront is free ("Data transferred out to Amazon CloudFront").
  The first 100 GB a month out to the internet is free across all services (same page).
- Expected cost: less than one cent. The exact storage price is in "Not verified".
- The lifecycle rule deletes `quarantine/` objects after 30 days. `incoming/` and
  `processed/` are kept until you delete them.

### SQS (2 queues, 2 dead-letter queues)

- Free every month: "1 million Amazon SQS requests". "Every Amazon SQS action counts as
  a request". Source: https://aws.amazon.com/sqs/pricing/
- Requests caused by documents: a few thousand (send, receive, delete).
- Requests caused by waiting: Lambda polls both queues all day, also when they are empty.
  Those receives count. See the warning "SQS polling" below. This can be the largest
  part of the SQS number.
- Expected cost: $0 to a few cents.

### DynamoDB (3 on-demand tables)

- Free every month: "25 GB of data storage". The free read and write capacity is for
  provisioned tables. On-demand tables have no free requests.
  Source: https://aws.amazon.com/dynamodb/pricing/on-demand/
- Use: about 20 writes and 100 reads per document: 4,000 writes and 20,000 reads.
- Price in the page's example (US East): "$0.6250 per million writes" and
  "$0.125 per million reads". That gives $0.0025 + $0.0025.
- Expected cost: about half a cent.

### Aurora DSQL (1 single-Region cluster)

- Free every month: "your first 100,000 DPUs and 1 GB of storage".
  Source: https://aws.amazon.com/rds/aurora/dsql/pricing/
- Above that, the page's example for US East (Ohio) uses $8 per million DPUs and
  $0.33 per GB-month. An idle cluster has no DPU charge.
- DPUs cannot be worked out from a request count. They depend on what each query does.
  So there is no honest number for the demo here. The data is small (a few MB), so storage
  fits in the free 1 GB.
- Expected cost: $0 if the month stays under 100,000 DPUs. Check it. See the warning.

### Step Functions (1 STANDARD state machine)

- Free every month, with no end date: "4,000 free state transitions per month".
  Source: https://aws.amazon.com/step-functions/pricing/
- A good run has 2 task states. A failed run has more, because "each retry will be
  charged as an additional state transition". Take 10 as the worst case per run.
- Use: 40 runs x 10 = 400 transitions at most. That is 10 % of the free amount.
- Above the free tier the page's example uses $0.000025 per transition (US East).
- Expected cost: $0.

### EventBridge Scheduler (1 schedule)

- Free every month: "14,000,000 invocations". Source: https://aws.amazon.com/eventbridge/pricing/
- Use: 30. Expected cost: $0.

### CloudWatch (logs, alarms, metrics)

- Free every month: "5 GB Data (ingestion, archive storage, and data scanned by Logs
  Insights queries)", "10 metrics", "10 alarm metrics" (standard resolution),
  "3 custom dashboards". Source: https://aws.amazon.com/cloudwatch/pricing/
- Logs: six log groups with 7 days of retention. Demo traffic writes well under 1 GB.
- Alarms: 9 by default. That fits in the free 10. See "Alarm count" below.
- Metrics: the functions write custom metrics in the namespace `SettleDesk`
  (`Metrics__Provider = "Emf"`). This can pass the free 10. See the warning.
- Expected cost: $0 for logs and alarms. Custom metrics: see the warning.

### SNS (1 topic, 1 email subscription)

- Free every month: "1 million publishes" and "no charges for the first 1,000
  notifications over email". Source: https://aws.amazon.com/sns/faqs/
- Use: fewer than 50 emails. Expected cost: $0.

### Systems Manager Parameter Store (2 SecureString parameters)

- Standard parameters have no storage charge. API calls on standard parameters at
  standard throughput are free. Source: https://aws.amazon.com/systems-manager/pricing/
- Expected cost: $0.

### AWS Budgets (1 budget)

- "You can monitor and receive notifications on your budgets free of charge."
  Source: https://aws.amazon.com/aws-cost-management/aws-budgets/pricing/
- The budget has no actions. Expected cost: $0.

### IAM, the GitHub OIDC provider, the Terraform state bucket

- IAM roles and the OIDC provider have no price. The state bucket holds a few hundred KB.
- Expected cost: less than one cent.

### Extraction with Claude (optional)

- The default is `extraction_provider = "Deterministic"`. It calls nothing outside AWS.
- With `Claude`, Anthropic bills the model calls, not AWS. That cost is not on this page.

## Alarm count

CloudWatch gives 10 free alarm metrics. The full list that was wanted has 14 alarms.
So the default set is 9:

| Alarms | Count |
| --- | --- |
| Dead-letter queue is not empty (ingest, match) | 2 |
| Function errors (api, migrate, extract, match, reconcile) | 5 |
| Reconciliation execution failed | 1 |
| API function URL answered 5xx | 1 |
| **Total** | **9** |

Dropped by default: the two "oldest message is older than 5 minutes" alarms and the three
worker throttle alarms. A stuck queue still shows up, because its messages end in the
dead-letter queue after three receives. Set `extra_alarms = true` to add the five. Then
there are 14 alarms and 4 of them are billed. The page's example price is $0.10 per
standard alarm metric per month, so about $0.40 a month.

## Warnings

- **No ALB.** A load balancer bills for every hour it exists. CloudFront calls the Lambda
  function URL directly. Do not add an ALB or API Gateway "to make it cleaner".
- **No NAT Gateway, no VPC.** A NAT gateway bills by the hour and by the GB. The functions
  are not in a VPC, so they need none. Do not move them into a VPC.
- **No RDS, EKS, ECS or EC2.** Nothing in this design bills while idle.
- **Aurora DSQL usage.** Watch DPUs and storage in the DSQL console and in the bill from
  the first day. 100,000 DPUs a month are free. This page cannot predict the demo's DPU
  use. A script that loops over the API, or a test run against the cloud database, can
  use the free amount quickly. Storage above 1 GB is billed per GB.
- **CloudFront plan terms.** The distribution is created as pay-as-you-go, which has the
  free tier above. CloudFront also sells flat-rate plans (Free $0, Pro $15, Business $200,
  Premium $1,000 a month; source: https://aws.amazon.com/cloudfront/pricing/). Terraform
  does not subscribe to one. If you choose one in the console, read the terms first:
  the Free plan allows 1 M requests and 100 GB, which is less than pay-as-you-go's free
  tier; a plan requires a WAF web ACL on the distribution; plans "may not be combined
  with any other offers"; cancelling takes effect at the end of the billing cycle.
  Source: https://docs.aws.amazon.com/AmazonCloudFront/latest/DeveloperGuide/flat-rate-pricing-plan.html
  and https://aws.amazon.com/cloudfront/faqs/
- **CloudWatch alarms.** Each alarm above 10 is billed. Other alarms in the same account
  count toward the 10 as well.
- **CloudWatch custom metrics.** The code defines 13 metric names. Each combination of
  name and dimension values is one metric. Only 10 are free. The page's example price is
  $0.30 per custom metric per month, and "charges are incurred only when metrics are sent
  to CloudWatch in a given hour". With a few demo hours a month this stays at cents. With
  traffic every hour it can reach several dollars. Check the `SettleDesk` namespace in the
  first week.
- **CloudWatch logs.** Retention is 7 days and the first 5 GB a month are free. A function
  that fails in a loop can write a lot. The dead-letter queues stop such loops after
  three receives.
- **SQS polling.** Lambda keeps asking both queues for messages, also when they are empty.
  Each ask is a request. Two idle queues can use more than the free 1 million requests
  a month. The extra is cents, but it is not zero. See "Not verified".
- **Step Functions transitions.** A STANDARD workflow bills per state transition and each
  retry counts. Do not start the state machine in a loop. Do not lower the schedule to
  every minute: 43,200 runs a month would pass the free 4,000 transitions at once.
- **SNS email.** The address must confirm the subscription, or no alarm email arrives.
  The first 1,000 emails a month are free. An alarm that flaps sends two emails per flap
  (alarm and OK).
- **Budgets.** A budget only sends email. It does not stop anything. Billing data is
  hours behind, so the email can arrive after the money is spent. Budgets with actions are
  free only for the first two. This design uses none.
- **Reserved concurrency on a new account.** Lambda keeps 100 units unreserved ("You can
  reserve up to the Unreserved account concurrency value minus 100"). A new account can
  have a quota so low that nothing is left to reserve. The apply then fails. Set
  `worker_reserved_concurrency = -1` in that case.
- **Tear down when you are done.** `scripts/teardown-aws.sh` empties the buckets, destroys
  the stack, deletes leftover log groups and lists what still has the tag
  `Project=SettleDesk`.

## Not verified

These could not be read on an official page on 2026-12-10, or cannot be known before a
real deployment. Treat each one as open.

- **Prices in `ca-central-1`.** Every price above comes from a worked example for a US
  Region, because the Region price tables did not load. This affects Lambda, DynamoDB,
  CloudWatch, Step Functions and DSQL. Free-tier amounts do not depend on the Region.
  Check with https://calculator.aws/ before relying on a price.
- **S3 storage and request prices.** The page did not show the S3 Standard price per GB
  or per PUT. The expected cost "less than one cent" assumes a price of a few cents per
  GB-month, which is a memory, not a reading.
- **SQS price per million requests.** The table did not load.
- **How many empty receives Lambda makes.** The warning about idle queues comes from
  experience (about 15 polls a minute per queue, near 650,000 a month). It was not found
  on an AWS page that day. Measure `NumberOfEmptyReceives` after deploying.
- **Aurora DSQL in `ca-central-1`.** The pricing page names US Regions only. That the
  service and its free tier exist in `ca-central-1` was not confirmed on that page.
- **Aurora DSQL DPUs for this workload.** Unknown until it runs.
- **Custom metric count.** The 13 metric names are from the code. The number of
  name-and-dimension combinations that reach CloudWatch was not measured. Whether metrics
  made from embedded metric format logs are billed exactly like other custom metrics is
  implied by the pricing page but not stated in one sentence.
- **Function URL price.** The Lambda pricing page lists no separate charge for function
  URLs. It also does not say "free" in words.
- **KMS requests.** The SecureString parameters use the AWS managed key `aws/ssm`. Each
  read decrypts once. Whether those requests are free at this volume was not checked.
- **The account's Free Tier type.** Accounts opened after mid-2025 can be on a "free
  plan" that runs on credits, closes after 6 months and limits which services can be
  used (https://aws.amazon.com/free/). Whether every service here is available on that
  plan was not checked. The "always free" amounts above apply on both plans according
  to that page.
- **The concurrency quota of a new account.** Reports say new accounts start with a
  quota of 10. No AWS page was read for that number. Look at Service Quotas in the
  account.
- **Taxes and currency.** Not included. AWS bills in USD.
- **The total.** No real invoice exists yet. Compare this page with the first bill and
  correct it.

## Sources (read on 2026-12-10)

- https://aws.amazon.com/lambda/pricing/
- https://docs.aws.amazon.com/lambda/latest/dg/configuration-concurrency.html
- https://aws.amazon.com/cloudfront/pricing/
- https://aws.amazon.com/cloudfront/pricing/pay-as-you-go/
- https://aws.amazon.com/cloudfront/faqs/
- https://docs.aws.amazon.com/AmazonCloudFront/latest/DeveloperGuide/flat-rate-pricing-plan.html
- https://aws.amazon.com/s3/pricing/
- https://aws.amazon.com/sqs/pricing/
- https://docs.aws.amazon.com/AWSSimpleQueueService/latest/SQSDeveloperGuide/sqs-short-and-long-polling.html
- https://aws.amazon.com/dynamodb/pricing/on-demand/
- https://aws.amazon.com/rds/aurora/dsql/pricing/
- https://aws.amazon.com/step-functions/pricing/
- https://aws.amazon.com/eventbridge/pricing/
- https://aws.amazon.com/cloudwatch/pricing/
- https://aws.amazon.com/sns/faqs/
- https://aws.amazon.com/systems-manager/pricing/
- https://aws.amazon.com/aws-cost-management/aws-budgets/pricing/
- https://aws.amazon.com/free/
