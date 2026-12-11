#!/bin/sh
# Fails when a Terraform plan (terraform show -json) holds a resource type the project
# rules forbid: load balancers, NAT gateways, RDS, EC2 instances, ECS, EKS and other
# always-on billable resources. Prints the resource types of the plan either way.
#   scripts/check-plan.sh tfplan.json
set -eu

plan="${1:?usage: check-plan.sh <plan json>}"
python3 - "$plan" <<'PY'
import collections, json, re, sys

forbidden = re.compile(
    r"^aws_(lb|alb|elb|lb_.*|nat_gateway|eip|instance|launch_template|autoscaling_.*|"
    r"db_instance|rds_.*|ecs_.*|eks_.*|elasticache_.*|opensearch_.*|redshift_.*|"
    r"msk_.*|mq_.*|vpc_endpoint|vpc|subnet|internet_gateway|kinesis_.*|"
    r"secretsmanager_.*|apigatewayv2_.*|api_gateway_.*|globalaccelerator_.*|"
    r"dsql_cluster_peering|dynamodb_global_table)$")

with open(sys.argv[1], encoding="utf-8") as handle:
    plan = json.load(handle)

counts = collections.Counter(
    change["type"]
    for change in plan.get("resource_changes", [])
    if change["mode"] == "managed" and change["change"]["actions"] != ["no-op"])
for name, count in sorted(counts.items()):
    print(f"{count:4d}  {name}")
print(f"{sum(counts.values()):4d}  resources in the plan")

bad = sorted(name for name in counts if forbidden.match(name))
if bad:
    print("FORBIDDEN resource types in the plan: " + ", ".join(bad))
    sys.exit(1)
print("No load balancer, NAT gateway, RDS, EC2, ECS, EKS or other always-on billable resource in the plan.")
PY
