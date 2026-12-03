param(
  [string]$RepoName = "tailorfit-monorepo",
  [string]$Visibility = "private"
)

$ErrorActionPreference = "Stop"
git init
git add .
git commit -m "chore: initial TailorFit monorepo scaffold"
gh repo create $RepoName --$Visibility --source=. --remote=origin --push
Write-Host "Repository created and pushed: $RepoName"
