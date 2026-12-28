import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import test from 'node:test'
import { mergeLaunch, parseLaunch } from '../frontend/src/connection/launch.ts'

test('Desktop recognizes the session flags declared by the linked CLI', () => {
  const source = readFileSync(new URL('../backend/CrystalCode/CrystalCode/Commands/SessionLaunchSettings.cs', import.meta.url), 'utf8')
  const flags = [...source.matchAll(/CommandOption\("([^" ]+)/g)]
  assert.ok(flags.length > 0)
  for (const [, names] of flags) {
    for (const name of names.split('|')) {
      const args = ['--plan', '--work'].includes(name) ? [name] : [name, '1']
      assert.equal(Object.keys(parseLaunch(args)).length, 1, name)
    }
  }
})

test('preserves repeated paths, aliases, typed options and values containing equals', () => {
  assert.deepEqual(parseLaunch(['-p', 'local', '-m=a', '--fast', 'on', '--allow-read', 'a b',
    '--allow-read=c', '--pursue-limit=duration=30', '--agents-concurrency', '3']), {
    provider: 'local', model: 'a', speed: 'on', allowRead: ['a b', 'c'], pursueLimit: ['duration=30'], agentsConcurrency: 3,
  })
})

test('session overrides expire and do not conflict with the process mode', () => {
  const defaults = Object.freeze(parseLaunch(['--model', 'first', '--plan', '--thinking', 'high']))
  assert.deepEqual(mergeLaunch(defaults, { mode: 'work', model: 'second' }),
    { mode: 'work', model: 'second', thinking: 'high' })
  assert.deepEqual(mergeLaunch(defaults), { plan: true, model: 'first', thinking: 'high' })
  assert.deepEqual(parseLaunch([]), {})
})

test('invalid flags are reported before opening a session', () => {
  for (const args of [['--plan', '--work'], ['--model', '--plan'], ['--unknown'], ['--agents-concurrency=1.2']]) {
    assert.throws(() => parseLaunch(args))
  }
})
