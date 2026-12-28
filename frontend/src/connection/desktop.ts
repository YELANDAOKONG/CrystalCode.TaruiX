import { invoke, isTauri } from '@tauri-apps/api/core'
import { listen } from '@tauri-apps/api/event'
import { newRequestId } from './clientId'
import { CrystalClient } from '@/protocol/client'
import { ProtocolError, kindForStatus } from '@/protocol/errors'
import { parseEvent } from '@/protocol/parse'

import { mergeLaunch, parseLaunch } from './launch'
import type { SessionLaunchOptions } from '@/protocol/types'

let defaults: Promise<SessionLaunchOptions> | undefined
export function processOptions() {
  return defaults ??= invoke<string[]>('launch_arguments').then(parseLaunch)
}

export const desktop = isTauri()

interface Frame {
  id: string
  type: string
  result?: unknown
  params?: unknown
  error?: { message: string }
}

const pending = new Map<string, (frame: Frame) => void>()
let listening: Promise<void> | undefined

function subscribe() {
  listening ??= listen<Frame>('dotnet-bridge-frame', ({ payload }) => {
    pending.get(payload.id)?.(payload)
  }).then(() => {}).catch(error => {
    listening = undefined
    throw error
  })
  return listening
}

function send(frame: object) {
  return invoke<void>('bridge_send', { frame })
}

export async function callBridge<T>(method: string, params: object = {}, signal?: AbortSignal,
  onEvent?: (value: unknown) => void): Promise<T> {
  if (method === 'crystal.open') {
    const session = (params as { options?: SessionLaunchOptions }).options
    const options = mergeLaunch(await processOptions(), session)
    // The managed host applies these independently from trusted process arguments.
    delete options.home
    delete options.sessionStorage
    delete options.searchAllSessionStorages
    params = { ...params, options }
  } else if (method === 'crystal.history' || method === 'crystal.history.move') {
    await processOptions() // Validate startup flags before accessing history.
  }
  await subscribe()
  signal?.throwIfAborted()
  const id = newRequestId()
  return new Promise<T>((resolve, reject) => {
    function finish(error?: unknown, value?: unknown) {
      if (!pending.delete(id)) return
      signal?.removeEventListener('abort', abort)
      if (error) reject(error)
      else resolve(value as T)
    }
    function abort() {
      finish(new DOMException('Cancelled', 'AbortError'))
      void send({ type: 'cancel', id }).catch(() => {})
    }
    pending.set(id, frame => {
      if (frame.error) {
        const message = frame.error.message
        const status = /^\d{3} /.test(message) ? Number(message.slice(0, 3)) : 500
        finish(new ProtocolError(kindForStatus(status), message.replace(/^\d{3} /, ''), status))
      } else if (frame.type === 'event') {
        try { onEvent?.(frame.params) } catch (error) {
          finish(error)
          void send({ type: 'cancel', id }).catch(() => {})
        }
      } else finish(undefined, frame.result)
    })
    signal?.addEventListener('abort', abort, { once: true })
    void send({ type: onEvent ? 'stream' : 'request', id, method, params }).catch(error => finish(new Error(String(error))))
  })
}

type Route = { operation: string; method: string; parts: string[] }

function matchRoute(routes: Route[], verb: string, path: string) {
  const parts = path.split('/').map(decodeURIComponent)
  for (const route of routes) {
    if (!route.operation.startsWith(verb + ' ') || route.parts.length !== parts.length) continue
    const fields: Record<string, string> = {}
    if (route.parts.every((part, index) => {
      if (!part.startsWith('{')) return part === parts[index]
      fields[part.slice(1, -1)] = parts[index]!
      return true
    })) return { method: route.method, fields }
  }
  throw new ProtocolError('not-found', 'Unknown desktop operation: ' + verb + ' ' + path)
}

async function encodeFile(blob: Blob): Promise<string> {
  const reader = new FileReader()
  const ready = new Promise<string>((resolve, reject) => {
    reader.onload = () => resolve(String(reader.result).split(',')[1]!)
    reader.onerror = () => reject(reader.error)
  })
  reader.readAsDataURL(blob)
  return ready
}

function decodeFile(encoded: string) {
  const binary = atob(encoded)
  const bytes = new Uint8Array(binary.length)
  for (let index = 0; index < binary.length; index++) bytes[index] = binary.charCodeAt(index)
  return bytes
}

interface MediaResult {
  text?: string
  base64?: string
  mimeType: string
  fileName?: string
}

function mediaResponse(result: MediaResult) {
  const headers = new Headers({ 'Content-Type': result.mimeType })
  if (result.fileName) {
    const safe = result.fileName.replace(/["\r\n]/g, '_')
    headers.set('Content-Disposition', 'attachment; filename="' + safe.replace(/[^\x20-\x7e]/g, '_') + '"')
  }
  const body = result.base64 === undefined ? result.text : decodeFile(result.base64)
  return new Response(body, { headers })
}

// CrystalClient already owns parsing, validation and request IDs. Supply an in-memory
// response for that boundary and consume native event frames directly below.
export function workspaceClient(clientId: string) {
  let routes: Route[] = []
  return new DesktopClient({ baseUrl: '', token: null, clientId }, async (input, init) => {
    const [path, query] = input.split('?')
    const signal = init?.signal ?? undefined
    if (path === '/health') return Response.json(await callBridge('crystal.status', {}, signal))
    if (path === '/info') {
      const info = await callBridge<{ bridgeRoutes: Record<string, string> }>('crystal.info', {}, signal)
      routes = Object.entries(info.bridgeRoutes).map(([operation, method]) => ({
        operation, method, parts: operation.slice(operation.indexOf(' ') + 1).split('/'),
      }))
      return Response.json({ ...info, operations: routes.map(r => r.operation).concat('GET /events') })
    }
    const { method, fields } = matchRoute(routes, init?.method ?? 'GET', path!)
    const body = init?.body
    const content = body instanceof Blob ? { base64: await encodeFile(body) } : typeof body === 'string' ? JSON.parse(body) : {}
    const args = method === 'crystal.interactions.resolve'
      ? { ...fields, answer: content }
      : { ...Object.fromEntries(new URLSearchParams(query)), ...content, ...fields }
    const result = await callBridge<MediaResult>(method, args, signal)
    if (method === 'crystal.export' || (method === 'crystal.resources.get' && result.base64 !== undefined)) {
      return mediaResponse(result)
    }
    return Response.json(result)
  })
}

class DesktopClient extends CrystalClient {
  override stream(after: number, handlers: Parameters<CrystalClient['stream']>[1], signal: AbortSignal) {
    handlers.onOpen?.()
    return callBridge<void>('crystal.events', { after }, signal, value => {
      if (value && typeof value === 'object' && 'type' in value && value.type === 'resync') {
        handlers.onResync()
        return
      }
      const event = parseEvent(value)
      if (event) handlers.onEvent(event)
    })
  }
}
