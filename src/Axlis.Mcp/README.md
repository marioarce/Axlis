# Axlis.Mcp

![Axlis Banner](https://raw.githubusercontent.com/marioarce/Axlis/refs/heads/main/assets/banner.png)

An MCP server for the migration kit of [Axlis](https://github.com/marioarce/Axlis). It offers the `axlis migrate` commands of [Axlis.Cli](https://github.com/marioarce/Axlis/blob/develop/src/Axlis.Cli/README.md) to AI agents as tools. It has no rules of its own: each tool runs its command and returns the text of the command. It needs .NET 8 or later, talks over standard input and output, and opens no network port.

## Start

```
axlis-mcp [<root folder>] [--allow-decisions] [--allow-apply]
```

Add it to your client as a server that runs this command. The root folder is the current folder by default. Name the folder of your project when your client starts servers somewhere else.

## Skill

The Skill [axlis-migration](https://github.com/marioarce/Axlis/tree/develop/skills/axlis-migration) tells an agent the order of work and when to ask you. It follows the [Agent Skills format](https://agentskills.io/specification), and it also works with the command line alone. Copy the folder `skills/axlis-migration` to where your agent reads skills, in your project or in your user folder. The documentation of your agent names that place.

## Tools

| Tool | Command | Changes | Offered |
|------|---------|---------|---------|
| `migrate_scan` | `scan` | Nothing | Always |
| `migrate_catalog` | `catalog` | Catalog file | Always |
| `migrate_map` | `map` | Mapping file. Decisions of people stay. | Always |
| `migrate_plan` | `plan` | Nothing | Always |
| `migrate_status` | `status` | Nothing | Always |
| `migrate_check` | `check` | Nothing | Always |
| `migrate_convert_preview` | `convert` | Nothing | Always |
| `migrate_map_confirm` | `map confirm` | A decision | With `--allow-decisions` |
| `migrate_map_skip` | `map skip` | A decision | With `--allow-decisions` |
| `migrate_convert_apply` | `convert --apply` | Source code | With `--allow-apply` |

## What you allow

Without the options, an agent can look at the project and write the catalog and the mapping file, but it cannot decide which template a model has and cannot change code. You run `map confirm`, `map skip` and `convert --apply` yourself. With an option, the agent gets the tools, and their descriptions tell it to ask you first. An agent that can also run a terminal can run the commands there, whatever the options are.

`migrate_convert_apply` needs the names of the classes, so it changes the classes that you saw in the preview and not another batch. It is marked as destructive, so a client can ask you before each call.

Do not use converted classes on a real project yet: Glass Mapper and Axlis.ORM have not been tested side by side on a Sitecore site.

## Paths and values

- Paths start at the root folder. A path outside of it is refused, also a link that leads outside and a `source` or `catalog` in the mapping file.
- A value that starts with `-` is refused, so that a model name cannot act as an option.

## Long reports

A result has at most 400 lines and 40,000 characters. A longer report ends with the lines shown and the `startLine` of the next part, and the command runs again for each part. `migrate_convert_apply` gives the first part only, because a second run would have nothing left to change.
