// PostToolUse hook: formats a file the agent just wrote under dashboard/ with the dashboard's own Prettier, so a
// formatting slip never reaches the check. Files Prettier doesn't handle, or that .prettierignore skips, are left alone.
import { execFileSync } from 'node:child_process'
import { existsSync, readFileSync } from 'node:fs'
import path from 'node:path'

const input = JSON.parse(readFileSync(0, 'utf8'))
const file = input.tool_input?.file_path
const dashboard = path.join(process.env.CLAUDE_PROJECT_DIR ?? process.cwd(), 'dashboard')
const prettier = path.join(dashboard, 'node_modules', 'prettier', 'bin', 'prettier.cjs')
const relative = file ? path.relative(dashboard, path.resolve(file)) : '..'

if (relative.startsWith('..') || path.isAbsolute(relative) || !existsSync(prettier)) process.exit(0)
execFileSync(process.execPath, [prettier, '--write', '--ignore-unknown', '--log-level', 'warn', relative], { cwd: dashboard, stdio: 'inherit' })
