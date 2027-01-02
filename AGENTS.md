<!-- github-decision-privacy:start -->
## GitHub privacy and decision records

Apply this rule to public and private repositories, including files, commits, issues, pull requests, reviews, comments, boards, wikis, releases, logs and attachments.

- Keep conversations private. Never quote the user, attribute remarks to them, retell a chat, or publish prompts, transcripts, chat links, session IDs or screenshots of conversations. This also applies when a template asks for the original request.
- Write the decision in your own words. Give the goal, why the approach was chosen, scope, constraints, tradeoffs and how to verify it. Include open questions and the next action when relevant. Distinguish confirmed decisions from proposals. Preserve technical credit and permission limits.
- Use repository-relative paths, environment variables or generic placeholders. Omit local directories, usernames, hostnames, private addresses, machine-specific setup and secrets. Reference a safe project artifact for evidence.
- Before publishing, inspect the full diff, commit message, outgoing text and attachments. Redact private details or keep the affected material local. Publish only the context needed to continue the work.
<!-- github-decision-privacy:end -->

# Working on Fang & Forge

Read [WORKFLOW.md](WORKFLOW.md) and [PROJECT-ADAPTER.md](PROJECT-ADAPTER.md) before work and on resume.
Use [Project 79](https://github.com/users/KennyG1990/projects/79) for roadmap drafts, individual bug issues, claims, evidence, and AARs. Pass `--as <agent>` on every `ghboard` command.

- Build target: `dotnet build FangAndForgeMod.csproj -c Release` (`0` warnings, `0` errors) + `ModDoctor` (`0` findings) + ModWerks `ReleaseService.RunPreflight` (`ready=True`) & `LiveCore` `CompatibilityObserver` (`"Errors": []`). Never commit auto-generated `FangAndForge.csproj`.
- Always verify entity wildcard patterns directly against installed Vintage Story `1.22.8` entity JSONs (`%APPDATA%\Vintagestory\assets\survival\entities\`).
- Every behavioral fix requires real positive, negative, and (where state persists) save-reopen verification in VS `1.22.8` both standalone and co-enabled with Aetherkin before closing as `VERIFIED`.
- Follow [.agents/rules/vs-122-combat-hud-and-workflow.md](.agents/rules/vs-122-combat-hud-and-workflow.md): keep all work on a single owned non-`main` branch per repo, always push independently audited commits to `origin`, continuously distill valuable lessons into rules/skills, and close every task with concrete next-step recommendations.
