import type { SessionLaunchOptions } from '../protocol/types'

type EditableKey = Exclude<keyof SessionLaunchOptions, 'home' | 'sessionStorage' | 'searchAllSessionStorages' | 'plan' | 'work'>

// Mode covers --plan and --work as well as custom mode names.
export const groups = {
  standard: ['provider', 'model', 'thinking', 'approval', 'mode'],
  general: ['context', 'tier', 'speed', 'tokenEstimator', 'tokenEstimatorPlugin', 'theme'],
  access: ['allowRead', 'allowWrite', 'workspaceTrust', 'disableTool'],
  approval: ['approvalModel', 'approvalProvider', 'approvalModelId', 'approvalThinking', 'approvalTier', 'approvalSpeed', 'approvalContext'],
  extendedApproval: ['extendedApproval', 'extendedApprovalProvider', 'extendedApprovalModelId', 'extendedApprovalThinking', 'extendedApprovalTier', 'extendedApprovalSpeed', 'extendedApprovalContext', 'extendedApprovalTrigger', 'extendedApprovalPrimary'],
  compaction: ['compactionModel', 'compactionProvider', 'compactionModelId', 'compactionThinking', 'compactionTier', 'compactionSpeed', 'compactionContext'],
  topic: ['topic', 'topicProvider', 'topicModelId', 'topicThinking', 'topicTier', 'topicSpeed', 'topicContext'],
  pursueCompaction: ['pursueCompactionProvider', 'pursueCompactionModelId', 'pursueCompactionThinking', 'pursueCompactionTier', 'pursueCompactionSpeed', 'pursueCompactionContext'],
  pursue: ['pursueProvider', 'pursueModelId', 'pursueThinking', 'pursueTier', 'pursueSpeed', 'pursueContext', 'pursueLimit'],
  image: ['imageModel', 'imageProvider', 'imageModelId', 'imageThinking', 'imageTier', 'imageSpeed', 'imageContext'],
  audio: ['audioModel', 'audioProvider', 'audioModelId', 'audioThinking', 'audioTier', 'audioSpeed', 'audioContext'],
  video: ['videoModel', 'videoProvider', 'videoModelId', 'videoThinking', 'videoTier', 'videoSpeed', 'videoContext'],
  document: ['documentModel', 'documentProvider', 'documentModelId', 'documentThinking', 'documentTier', 'documentSpeed', 'documentContext'],
  agents: ['agents', 'agentsConcurrency', 'agentsModelCalls', 'agentsToolCalls', 'agentsDuration'],
  tools: ['promptSet', 'promptAttachments', 'promptAttachment', 'skills', 'externalTools', 'mcp', 'plugins', 'rules'],
  limits: ['modelCalls', 'toolCalls', 'duration', 'bashTimeout'],
} as const satisfies Record<string, readonly EditableKey[]>

export type LaunchKey = typeof groups[keyof typeof groups][number]
const fields = new Set<string>([...Object.values(groups).flat(), 'home', 'sessionStorage', 'searchAllSessionStorages'])

export function flagName(key: LaunchKey) {
  return '--' + key.replace(/^tokenEstimator/, 'estimator').replace(/[A-Z]/g, c => '-' + c.toLowerCase())
}

const aliases = new Map([
  ['-m', 'model'], ['-p', 'provider'], ['--fast', 'speed'],
  ['--estimator', 'tokenEstimator'], ['--estimator-plugin', 'tokenEstimatorPlugin'],
])
export const lists = new Set(['allowRead', 'allowWrite', 'disableTool', 'promptAttachment', 'pursueLimit'])

export function parseLaunch(args: string[]): SessionLaunchOptions {
  const result: Record<string, string | string[] | number | boolean> = {}
  for (let i = 0; i < args.length; i++) {
    const [flag, inline] = args[i].split(/=(.*)/s)
    const key = aliases.get(flag) ?? (flag.startsWith('--')
      ? flag.slice(2).replace(/-([a-z])/g, (_, c) => c.toUpperCase()) : '')
    if (key === 'plan' || key === 'work') {
      if (inline !== undefined) throw new Error(`${flag} takes no value`)
      result[key] = true
      continue
    }
    if (!fields.has(key)) {
      throw new Error(`Unknown Desktop option: ${flag}`)
    }
    const value = inline ?? args[++i]
    if (!value?.trim() || (inline === undefined && /^(-[mp]$|--)/.test(value))) {
      throw new Error(`Missing value for ${flag}`)
    }
    if (lists.has(key)) {
      const items = result[key] ??= []
      if (Array.isArray(items)) items.push(value)
    } else if (key === 'agentsConcurrency') {
      if (!/^\d+$/.test(value) || +value < 1 || +value > 2147483647) throw new Error('Invalid --agents-concurrency')
      result[key] = +value
    } else {
      result[key] = value
    }
  }
  if ([result.plan, result.work, result.mode].filter(Boolean).length > 1) {
    throw new Error('Pass only one of --plan, --work, or --mode.')
  }
  return result
}

export function mergeLaunch(process: SessionLaunchOptions, session: SessionLaunchOptions = {}) {
  const base = { ...process }
  if (session.mode || session.plan || session.work) {
    delete base.plan
    delete base.work
    delete base.mode
  }
  return { ...base, ...session }
}

const switches = new Set(['workspaceTrust', 'approvalModel', 'extendedApproval', 'extendedApprovalPrimary',
  'compactionModel', 'topic', 'imageModel', 'audioModel', 'videoModel', 'documentModel',
  'promptAttachments', 'agents', 'skills', 'externalTools', 'mcp', 'plugins'])

// Match ApprovalMode.Parse and ReviewRiskLevel.TryParse, including legacy aliases.
const approvals = ['plan', 'default', 'edit', 'review', 'audit', 'full']
const approvalAliases = ['autoedit', 'fullreview', 'full-review', 'fullauto', 'yolo']

export function draftError(draft: Partial<Record<LaunchKey, string>>) {
  for (const key of Object.values(groups).flat()) {
    const value = draft[key]?.trim().toLowerCase()
    if (!value) continue
    if (switches.has(key) && value !== 'on' && value !== 'off') return { key, expected: 'on / off' }
    if (key === 'approval' && !approvals.includes(value) && !approvalAliases.includes(value)) {
      return { key, expected: approvals.join(' / ') }
    }
    if (key === 'extendedApprovalTrigger' && !['low', 'medium', 'high', 'critical'].includes(value)) {
      return { key, expected: 'low / medium / high' }
    }
    if (key === 'agentsConcurrency' && (!/^\d+$/.test(value) || +value < 1 || +value > 2147483647)) {
      return { key, expected: '1–2147483647' }
    }
  }
}

export function draftOptions(draft: Partial<Record<LaunchKey, string>>) {
  const next: SessionLaunchOptions = {}
  for (const key of Object.values(groups).flat()) {
    const value = draft[key]?.trim()
    if (!value) continue
    const parsed = lists.has(key) ? value.split('\n').map(line => line.trim()).filter(Boolean)
      : key === 'agentsConcurrency' ? Number(value) : value
    Object.assign(next, { [key]: parsed })
  }
  return next
}
