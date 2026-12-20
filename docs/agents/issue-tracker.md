# Issue tracker: Local Markdown

Specs and tickets for this repo live as markdown files in `.scratch/`, a local folder that git ignores: they stay on this machine and out of every commit.

## Conventions

- One change per directory: `.scratch/<feature-slug>/`
- The spec is `.scratch/<feature-slug>/spec.md`
- Tickets, if the change needs them, are one file each at `.scratch/<feature-slug>/issues/<NN>-<slug>.md`, numbered from `01`, never a single combined tickets file
- A `Status:` line near the top of a spec or ticket says where it stands
- Comments and conversation history append to the bottom of the file under a `## Comments` heading

## When a ticket is finished

Tick its checklist and set `Status: done`.

## When a skill says "publish to the issue tracker"

Create a new file under `.scratch/<feature-slug>/` (creating the directory if needed).

## When a skill says "fetch the relevant ticket"

Read the file at the referenced path. The user will normally pass the path or the issue number directly.
