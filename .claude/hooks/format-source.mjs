// PostToolUse hook: formats a Go, firmware C or backend C# file the agent just wrote with the formatter
// scripts/check.sh checks it with, so a formatting slip is fixed before the check.
import { execFileSync } from 'node:child_process'
import { existsSync, readdirSync, readFileSync } from 'node:fs'
import os from 'node:os'
import path from 'node:path'

const input = JSON.parse(readFileSync(0, 'utf8'))
const file = input.tool_input?.file_path
const root = process.env.CLAUDE_PROJECT_DIR ?? process.cwd()
const relative = file ? path.relative(root, path.resolve(file)) : '..'

if (/^(contract|simulator)\/.*\.go$/.test(relative)) {
  execFileSync('gofmt', ['-w', relative], { cwd: root, stdio: 'inherit' })
} else if (/^firmware\/.*\.[ch]$/.test(relative)) {
  execFileSync(clangFormat(), ['-i', relative], { cwd: root, stdio: 'inherit' })
} else if (/^backend\/.*\.cs$/.test(relative)) {
  // Whitespace only: the check's style and analyzer rules need the whole solution loaded, too slow for every edit.
  execFileSync('dotnet', ['format', 'whitespace', '--folder', '.', '--include', path.relative('backend', relative)], {
    cwd: path.join(root, 'backend'),
    stdio: 'inherit',
  })
}

// ESP-IDF's installer puts clang-format in esp-clang, off the path until ESP-IDF is exported.
function clangFormat() {
  const tools = path.join(os.homedir(), '.espressif', 'tools', 'esp-clang')
  const installed = existsSync(tools) ? readdirSync(tools).sort().reverse() : []
  for (const version of installed) {
    const bin = path.join(tools, version, 'esp-clang', 'bin', 'clang-format')
    if (existsSync(bin)) return bin
  }
  return 'clang-format'
}
