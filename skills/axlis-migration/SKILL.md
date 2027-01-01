---
name: axlis-migration
description: Move the Glass Mapper or Synthesis model classes of a Sitecore project to Axlis.ORM with the Axlis migration kit, one batch at a time. Use it when someone wants to migrate, convert or check Sitecore models, leave Glass Mapper or Synthesis, map classes to templates, or see how far such a migration is.
compatibility: Needs the tools of the Axlis.Mcp server, or a terminal with the axlis command of Axlis.Cli.
---

# Move Sitecore models to Axlis.ORM

The migration kit reads the code and the templates of a project, and rewrites model classes. It decides what it can do. You bring the order of work, explain its results and ask the person at the right moments.

Each step has a tool of the `Axlis.Mcp` server and a command of the `axlis` tool. Use the server when its tools are there, otherwise the command line. If you have neither, ask the person to install `Axlis.Mcp` or `Axlis.Cli`.

| Step | Tool | Command |
|------|------|---------|
| Write the template catalog | `migrate_catalog` | `axlis migrate catalog` |
| Count the models | `migrate_scan` | `axlis migrate scan` |
| Find the templates | `migrate_map` | `axlis migrate map` |
| Record a template | `migrate_map_confirm` | `axlis migrate map confirm` |
| Skip a model | `migrate_map_skip` | `axlis migrate map skip` |
| List the batches | `migrate_plan` | `axlis migrate plan` |
| Show the changes | `migrate_convert_preview` | `axlis migrate convert` |
| Write the changes | `migrate_convert_apply` | `axlis migrate convert --apply` |
| Check converted classes | `migrate_check` | `axlis migrate check` |
| Compare values before and after | `migrate_compare` | `axlis migrate compare` |
| See how far it is | `migrate_status` | `axlis migrate status` |

The results of the commands say what they found and why. Read them, and do not guess at what they do not say. `axlis --help` and the [README of Axlis.Cli](https://github.com/marioarce/Axlis/blob/develop/src/Axlis.Cli/README.md) have the details. A long result of a tool ends with the `startLine` of its next part. Read all parts before you report.

With the command line, run all commands from one folder, normally the root of the repository. The catalog and the mapping file `axlis-migration.json` are written and read there.

## Order of work

1. **Prepare.** Ask where the source code is and where the templates come from. Check that the project is in source control and has no open changes. If it has, ask before you go on. Converted classes need `Axlis.ORM.Core`. Check whether the projects with the models reference it, directly or through another `Axlis.ORM` package. If not, propose to add it and wait for a yes, before the first write.
2. **Catalog.** Write it from the serialized items of the project, or ask the person for an export of the running site. See [references/catalog.md](references/catalog.md).
3. **Scan.** Report how many models there are, what is unclear and what the kit does not support. If there are Synthesis models, say at once that they can be mapped and planned, but not converted yet.
4. **Map.** Write the mapping file. For each model that is still open, propose one template and give the reason. The person decides. Record each decision. See [references/decisions.md](references/decisions.md).
5. **Plan.** Explain the next batch and what blocks it.
6. **Preview.** Convert without writing. Show the changes, the blocked classes and the reasons.
7. **Apply.** After a yes, write the changes. Name the same classes that the person saw. Then build the project, run its tests and run the check.
8. **Compare.** Proof that the converted classes give the same values needs two snapshots of a test site: one from before the conversion and one from after it, with the new build and the bridge. The person makes them with the [snapshot page](https://github.com/marioarce/Axlis/tree/develop/samples/Axlis.Migration.Snapshot.GlassMapper.Sitecore102). Ask for the first one before the first write. Compare the two and report each difference. Do not decide that a difference is fine. A snapshot has content of the site: keep it out of source control.
9. **Finish the batch.** One batch is one commit or one pull request, together with the mapping file. Run the status and go back to step 5.

## When to ask a person

| Moment | Rule |
|--------|------|
| Recording a template, or skipping a model | Only for the models that the person named or agreed to. A list may be agreed to at once. A general "go on" is not a decision about a template. |
| Writing the changes | Only for the classes whose changes the person has seen |
| A class with its own logic | Show it, propose the change and wait |
| A replacement for a base class, or an entry in `baseClasses` or `implementations` | Propose it and wait |
| An error of the check, or a build that fails | Report it. Do not change the mapping file to make it pass. |

These rules are the same with the server and with the command line. When the server is connected and does not offer a tool that records a decision or writes code, the person has not allowed it. Give them the command to run, and do not run it yourself.

## Limits to tell the person

- When several classes implement an interface and none has its name without the `I`, the entry of the interface lists them. Ask the person which one to name in `implementations`.
- For an interface with a template and no class, the conversion writes a new class file. Show it like any other change. When a project file lists its files one by one, the person adds the new file to it.
- The report of the conversion names the field types that it does not know. Ask the person how each one stores its value. Only when they say that it is like a known type, add it to `fieldTypes` in the mapping file. Do not guess this from the name.
- A converted class needs the package `Axlis.ORM.Bridge.GlassMapper.Sitecore102` as long as the site has Glass Mapper. The person installs it and runs its check page on the site first.
- A property that calls `GlassBridge.Read` needs Glass Mapper. The status counts these calls. When the class of such a value is converted, convert the classes that the report names once more.
- The scan reads only the model type of a view. Before the old library is removed, a person checks the views.
- Synthesis models are counted and mapped, but not converted yet.
