# One VPC with public subnets only: no NAT gateway, no load balancer. The single Fargate task
# gets a public IP for outbound calls (ERDDAP, ECCC, ECR, SSM, Neon) and accepts inbound
# traffic only from the API Gateway VPC link's security group.

data "aws_availability_zones" "available" {
  state = "available"
}

locals {
  azs = slice(data.aws_availability_zones.available.names, 0, var.subnet_count)
}

resource "aws_vpc" "this" {
  cidr_block           = var.cidr_block
  enable_dns_support   = true
  enable_dns_hostnames = true # Cloud Map private DNS needs both.

  tags = { Name = var.name }
}

resource "aws_internet_gateway" "this" {
  vpc_id = aws_vpc.this.id
  tags   = { Name = var.name }
}

resource "aws_subnet" "public" {
  count = var.subnet_count

  vpc_id            = aws_vpc.this.id
  availability_zone = local.azs[count.index]
  cidr_block        = cidrsubnet(var.cidr_block, 8, count.index)
  # Off on purpose: ECS assigns the task's public IP explicitly (assign_public_ip), and nothing
  # else in these subnets should get one.
  map_public_ip_on_launch = false

  tags = { Name = "${var.name}-public-${local.azs[count.index]}" }
}

resource "aws_route_table" "public" {
  vpc_id = aws_vpc.this.id
  tags   = { Name = "${var.name}-public" }
}

resource "aws_route" "internet" {
  route_table_id         = aws_route_table.public.id
  destination_cidr_block = "0.0.0.0/0"
  gateway_id             = aws_internet_gateway.this.id
}

resource "aws_route_table_association" "public" {
  count          = var.subnet_count
  subnet_id      = aws_subnet.public[count.index].id
  route_table_id = aws_route_table.public.id
}

# ---------------------------------------------------------------------------
# Security groups. Both live here so neither module has to know about the other.
# ---------------------------------------------------------------------------

resource "aws_security_group" "vpc_link" {
  name        = "${var.name}-vpc-link"
  description = "API Gateway VPC link: outbound to the API task only"
  vpc_id      = aws_vpc.this.id
  tags        = { Name = "${var.name}-vpc-link" }
}

resource "aws_security_group" "task" {
  name        = "${var.name}-task"
  description = "API task: inbound from the VPC link only; outbound HTTPS and Postgres"
  vpc_id      = aws_vpc.this.id
  tags        = { Name = "${var.name}-task" }
}

resource "aws_vpc_security_group_egress_rule" "vpc_link_to_task" {
  security_group_id            = aws_security_group.vpc_link.id
  description                  = "To the API task"
  ip_protocol                  = "tcp"
  from_port                    = var.app_port
  to_port                      = var.app_port
  referenced_security_group_id = aws_security_group.task.id
}

resource "aws_vpc_security_group_ingress_rule" "task_from_vpc_link" {
  security_group_id            = aws_security_group.task.id
  description                  = "From the API Gateway VPC link"
  ip_protocol                  = "tcp"
  from_port                    = var.app_port
  to_port                      = var.app_port
  referenced_security_group_id = aws_security_group.vpc_link.id
}

resource "aws_vpc_security_group_egress_rule" "task_https" {
  security_group_id = aws_security_group.task.id
  description       = "HTTPS to ERDDAP, ECCC, ECR, SSM, CloudWatch Logs"
  ip_protocol       = "tcp"
  from_port         = 443
  to_port           = 443
  cidr_ipv4         = "0.0.0.0/0"
}

resource "aws_vpc_security_group_egress_rule" "task_postgres" {
  security_group_id = aws_security_group.task.id
  description       = "Postgres (TLS) to Neon"
  ip_protocol       = "tcp"
  from_port         = 5432
  to_port           = 5432
  cidr_ipv4         = "0.0.0.0/0"
}

# The task resolves names through the VPC resolver (Route 53 Resolver at the VPC base + 2),
# which a security group does not filter, so no DNS egress rule is needed.
