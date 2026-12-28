# Working on Fang & Forge

Read [WORKFLOW.md](WORKFLOW.md) and [PROJECT-ADAPTER.md](PROJECT-ADAPTER.md) before work and on resume.
Use [Project 79](https://github.com/users/KennyG1990/projects/79) for roadmap drafts, individual bug issues, claims, evidence, and AARs. Pass `--as <agent>` on every `ghboard` command.

- Build target: `dotnet build FangAndForgeMod.csproj -c Release` (`0` warnings, `0` errors) + `ModDoctor` (`0` findings). Never commit auto-generated `FangAndForge.csproj`.
- Always verify entity wildcard patterns directly against installed Vintage Story `1.22.8` entity JSONs (`%APPDATA%\Vintagestory\assets\survival\entities\`).
- Every behavioral fix requires real positive, negative, and (where state persists) save-reopen verification in VS `1.22.8` both standalone and co-enabled with Aetherkin before closing as `VERIFIED`.
