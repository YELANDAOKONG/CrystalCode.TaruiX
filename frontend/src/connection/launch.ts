import type { SessionLaunchOptions } from '../protocol/types'

// Only accept session fields, never arbitrary host arguments.
const strings = new Set(`
provider model home approval approvalModel approvalProvider approvalModelId approvalThinking
approvalTier approvalSpeed approvalContext extendedApproval extendedApprovalProvider
extendedApprovalModelId extendedApprovalThinking extendedApprovalTier extendedApprovalSpeed
extendedApprovalContext extendedApprovalTrigger extendedApprovalPrimary compactionModel
compactionProvider compactionModelId compactionThinking compactionTier compactionSpeed
compactionContext topic topicProvider topicModelId topicThinking topicTier topicSpeed topicContext
pursueProvider pursueModelId pursueThinking pursueTier pursueSpeed pursueContext
pursueCompactionProvider pursueCompactionModelId pursueCompactionThinking pursueCompactionTier
pursueCompactionSpeed pursueCompactionContext imageModel imageProvider imageModelId imageThinking
imageTier imageSpeed imageContext audioModel audioProvider audioModelId audioThinking audioTier
audioSpeed audioContext videoModel videoProvider videoModelId videoThinking videoTier videoSpeed
videoContext documentModel documentProvider documentModelId documentThinking documentTier
documentSpeed documentContext mode thinking context tier speed tokenEstimator tokenEstimatorPlugin
promptSet promptAttachments agents agentsModelCalls agentsToolCalls agentsDuration skills
externalTools mcp plugins rules theme workspaceTrust sessionStorage searchAllSessionStorages
modelCalls toolCalls duration bashTimeout
`.trim().split(/\s+/))

const aliases = new Map([
  ['-m', 'model'], ['-p', 'provider'], ['--fast', 'speed'],
  ['--estimator', 'tokenEstimator'], ['--estimator-plugin', 'tokenEstimatorPlugin'],
])
const lists = new Set(['allowRead', 'allowWrite', 'disableTool', 'promptAttachment', 'pursueLimit'])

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
    if (!strings.has(key) && !lists.has(key) && key !== 'agentsConcurrency') {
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
