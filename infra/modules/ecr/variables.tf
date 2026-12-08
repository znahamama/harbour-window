variable "name" {
  description = "Repository name."
  type        = string
}

variable "keep_images" {
  description = "Images kept by the lifecycle rule."
  type        = number
  default     = 5
}
