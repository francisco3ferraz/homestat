#!/bin/sh
# Stages the working tree's changes to the given files, leaving out every hunk whose added or removed lines contain one
# of the --drop texts. It commits one piece of work from files that also carry another, such as a ticket's own changes
# beside the uncommitted fake SHT31, since `git add -p` needs a terminal.
#   scripts/stage-hunks.sh --drop FAKE_SHT31 firmware/main/main.c firmware/components/core/core.c
set -eu

drops=''
while [ "${1:-}" = --drop ]; do
	[ -n "${2:-}" ] || { echo "stage-hunks: --drop needs a text" >&2; exit 2; }
	drops="$drops$2
"
	shift 2
done
if [ -z "$drops" ] || [ $# -eq 0 ]; then
	echo "usage: scripts/stage-hunks.sh --drop <text> [--drop <text>]... <file>..." >&2
	exit 2
fi

# A file's header goes out only with its first kept hunk, as git apply refuses a header with no hunks.
patch=$(git diff -- "$@" | awk -v drops="$drops" '
	BEGIN { n = split(drops, d, "\n") }
	function flush() {
		if (hunk != "" && !dropped) { out = out header hunk; header = "" }
		hunk = ""; dropped = 0
	}
	/^diff --git / { flush(); header = $0 "\n"; inheader = 1; next }
	/^@@/ { flush(); inheader = 0; hunk = $0 "\n"; next }
	inheader { header = header $0 "\n"; next }
	{
		hunk = hunk $0 "\n"
		if (/^[-+]/) for (i = 1; i <= n; i++) if (d[i] != "" && index($0, d[i])) dropped = 1
	}
	END { flush(); printf "%s", out }
')

if [ -z "$patch" ]; then
	echo "stage-hunks: every change to those files mentions a --drop text; nothing staged" >&2
	exit 1
fi
printf '%s\n' "$patch" | git apply --cached
git diff --cached --stat -- "$@"
