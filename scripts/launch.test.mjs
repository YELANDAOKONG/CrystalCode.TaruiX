import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import test from 'node:test'
import { mergeLaunch, parseLaunch, groups, draftOptions, draftError, flagName } from '../frontend/src/connection/launch.ts'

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

test('advanced covers every editable engine option once, with plan and work under mode', () => {
  const source = readFileSync(new URL('../backend/CrystalCode/CrystalCode.Engine/Launch/SessionLaunchOptions.cs', import.meta.url), 'utf8')
  const properties = [...source.matchAll(/(\w+) \{ get; init; \}/g)].map(([, name]) => name[0].toLowerCase() + name.slice(1))
  const excluded = ['home', 'sessionStorage', 'searchAllSessionStorages', 'plan', 'work']
  const keys = Object.values(groups).flat()
  assert.deepEqual(keys.sort(), properties.filter(key => !excluded.includes(key)).sort())
  for (const key of keys) {
    assert.deepEqual(draftOptions({ [key]: '1' }), parseLaunch([flagName(key), '1']))
  }
})

test('draft ignores storage overrides and preserves repeated values and typed fields', () => {
  assert.deepEqual(draftOptions({
    home: '/other', sessionStorage: 'json', searchAllSessionStorages: 'off',
    model: '  ', allowRead: 'one two\n\nthree', agentsConcurrency: '4', workspaceTrust: 'off',
  }), { allowRead: ['one two', 'three'], agentsConcurrency: 4, workspaceTrust: 'off' })
})

test('plain text launch fields validate switches, risk levels and approval aliases without restricting custom modes', () => {
  for (const approval of ['plan', ' Default ', 'edit', 'review', 'audit', 'full', 'autoedit', 'full-review', 'fullreview', 'fullauto', 'yolo', '']) {
    assert.equal(draftError({ approval, mode: 'my-mode', extendedApprovalTrigger: 'Critical', plugins: 'OFF' }), undefined)
  }
  for (const [key, value] of Object.entries({ approval: 'auto', extendedApprovalTrigger: 'max', workspaceTrust: 'true', agentsConcurrency: '0' })) {
    assert.equal(draftError({ [key]: value })?.key, key)
  }
  assert.deepEqual(draftOptions({ approval: ' ', plugins: '', mode: ' custom ' }), { mode: 'custom' })
})
