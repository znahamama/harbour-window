output "vpc_id" {
  value = aws_vpc.this.id
}

output "public_subnet_ids" {
  value = aws_subnet.public[*].id
}

output "vpc_link_security_group_id" {
  value = aws_security_group.vpc_link.id
}

output "task_security_group_id" {
  value = aws_security_group.task.id
}
