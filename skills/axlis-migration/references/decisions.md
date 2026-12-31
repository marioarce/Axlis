# Decisions of a person

## The template of a model

The result of `map` gives each open model a reason and, where it can, candidates. For each model, propose one template and say why: the names, the fields that fit and the fields that do not. If nothing fits, say so and ask. A model that should not be converted can be skipped.

Record a decision with `migrate_map_confirm` or `migrate_map_skip`, or with `axlis migrate map confirm <model> <template ID or path>` and `axlis migrate map skip <model>`. Name the model with its namespace. A new run of `map` keeps the decisions.

## Base classes and interfaces

The mapping file has two lists that you edit by hand, only after a yes:

- `baseClasses` names the replacement of a base class of the project. The replacement is new code of the project. Propose it first.
- `implementations` names the class to create for an interface that several classes implement.

Their format and what a replacement needs are in the [README of Axlis.Cli](https://github.com/marioarce/Axlis/blob/develop/src/Axlis.Cli/README.md#your-own-base-class).

## A blocked class

The preview names each reason. A class is converted completely or not at all. Do not remove or rewrite members to get it through without asking: they are behavior of the project.
