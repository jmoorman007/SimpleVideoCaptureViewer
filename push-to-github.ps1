$ErrorActionPreference = "Stop"

git --git-dir=.gitdata --work-tree=. push -u origin main
git --git-dir=.gitdata --work-tree=. push origin v1.0.0
