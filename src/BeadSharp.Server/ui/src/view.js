// 纯展示派生：与 Avalonia 客户端保持同一套文案与图标，方便两边对照。

export const isClosed = (issue) => (issue?.status ?? '') === 'closed'

export function statusGlyph(issue) {
  switch (issue?.status) {
    case 'closed':
      return '✓'
    case 'in_progress':
      return '◐'
    case 'blocked':
      return '●'
    case 'deferred':
      return '❄'
    case 'pinned':
      return '📌'
    default:
      return '○'
  }
}

export function typeGlyph(issue) {
  switch (issue?.issue_type) {
    case 'epic':
      return '⚓'
    case 'bug':
      return '▲'
    case 'feature':
      return '✦'
    case 'chore':
      return '✎'
    case 'decision':
      return '§'
    case 'spike':
      return '⚡'
    case 'story':
      return '◈'
    case 'milestone':
      return '⚑'
    default:
      return '●'
  }
}

export function statusLabel(status) {
  switch (status) {
    case 'in_progress':
      return 'In Progress'
    case 'blocked':
      return 'Blocked'
    case 'deferred':
      return 'Backlog'
    case 'closed':
      return 'Done'
    case 'pinned':
      return 'Pinned'
    case 'open':
      return 'Open'
    default:
      return status || 'Unknown'
  }
}

export function typeLabel(type) {
  if (!type) return 'Task'
  return type.charAt(0).toUpperCase() + type.slice(1)
}

export function priorityLabel(priority) {
  return Number.isInteger(priority) ? `P${priority}` : 'P2'
}

export function relativeTime(value) {
  if (!value) return '—'
  const at = new Date(value)
  if (Number.isNaN(at.getTime())) return '—'

  const delta = Math.max(0, Date.now() - at.getTime())
  const minutes = delta / 60000
  if (minutes < 1) return '刚刚'
  if (minutes < 60) return `${Math.floor(minutes)} 分钟前`
  if (minutes < 60 * 24) return `${Math.floor(minutes / 60)} 小时前`
  if (minutes < 60 * 24 * 30) return `${Math.floor(minutes / 1440)} 天前`

  const pad = (n) => String(n).padStart(2, '0')
  return `${at.getFullYear()}-${pad(at.getMonth() + 1)}-${pad(at.getDate())}`
}

export function clockText(value) {
  const at = value instanceof Date ? value : new Date(value)
  if (Number.isNaN(at.getTime())) return '—'
  const pad = (n) => String(n).padStart(2, '0')
  return `${pad(at.getHours())}:${pad(at.getMinutes())}:${pad(at.getSeconds())}`
}

const compareIssues = (a, b) =>
  (a.priority ?? 2) - (b.priority ?? 2) ||
  String(b.updated_at ?? '').localeCompare(String(a.updated_at ?? '')) ||
  String(a.id).localeCompare(String(b.id))

/** parent-child 依赖的 depends_on_id 就是父任务；父任务不在当前集合里时该节点升为根。 */
export function buildTree(issues) {
  const byId = new Map(issues.map((issue) => [issue.id, issue]))
  const parentOf = new Map()

  for (const issue of issues) {
    const edge = (issue.dependencies ?? []).find((dep) => dep.type === 'parent-child')
    const parent = edge?.depends_on_id
    if (parent && parent !== issue.id && byId.has(parent)) parentOf.set(issue.id, parent)
  }

  const childrenOf = new Map()
  const roots = []
  for (const issue of issues) {
    const parent = parentOf.get(issue.id)
    if (parent) {
      if (!childrenOf.has(parent)) childrenOf.set(parent, [])
      childrenOf.get(parent).push(issue)
    } else {
      roots.push(issue)
    }
  }

  roots.sort(compareIssues)
  for (const list of childrenOf.values()) list.sort(compareIssues)

  return { issues, roots, childrenOf, parentOf }
}

/** 叶子任务口径的完成度：叶子即自身状态，聚合节点累加子节点。 */
export function progressOf(tree, issue, stack = new Set()) {
  const children = tree.childrenOf.get(issue.id) ?? []
  if (stack.has(issue.id) || children.length === 0) {
    return { done: isClosed(issue) ? 1 : 0, total: 1 }
  }

  stack.add(issue.id)
  let done = 0
  let total = 0
  for (const child of children) {
    const item = progressOf(tree, child, stack)
    done += item.done
    total += item.total
  }
  stack.delete(issue.id)
  return { done, total }
}

export function progressText(tree, issue) {
  const { done, total } = progressOf(tree, issue)
  const percent = total === 0 ? 0 : Math.round((done * 100) / total)
  return { text: `${done}/${total} · ${percent}%`, done, total }
}

/**
 * 把树按展开状态摊平成可见行。isExpanded(id, depth) 由调用方决定默认值，
 * 父子成环的节点兜底补成根，保证每个任务都出现在树里。
 */
export function flattenTree(tree, isExpanded) {
  const rows = []
  const visited = new Set()

  const walk = (issue, depth) => {
    if (visited.has(issue.id)) return
    visited.add(issue.id)

    const children = tree.childrenOf.get(issue.id) ?? []
    const expanded = children.length > 0 && isExpanded(issue.id, depth)
    rows.push({ issue, depth, hasChildren: children.length > 0, expanded })
    if (!expanded) return
    for (const child of children) walk(child, depth + 1)
  }

  for (const root of tree.roots) walk(root, 0)
  for (const issue of tree.issues) {
    if (!visited.has(issue.id)) walk(issue, 0)
  }

  return rows
}

export function dependencyRows(detail) {
  const deps = detail?.issue?.dependencies ?? []
  return deps.filter((dep) => dep.type !== 'parent-child')
}

export function parentIdOf(issue) {
  const edge = (issue?.dependencies ?? []).find((dep) => dep.type === 'parent-child')
  return edge?.depends_on_id ?? null
}

const diffFields = [
  ['status', '状态'],
  ['priority', '优先级'],
  ['issue_type', '类型'],
  ['assignee', '指派'],
  ['owner', '负责人'],
  ['title', '标题'],
  ['description', '描述'],
  ['design', '设计'],
  ['acceptance_criteria', '验收'],
  ['notes', '备注'],
  ['labels', '标签']
]

const flat = (value) => {
  if (value === null || value === undefined) return ''
  if (Array.isArray(value)) return value.join(' / ')
  if (typeof value === 'string') return value.replace(/\s+/g, ' ').trim()
  return String(value)
}

const shortText = (text, max = 80) => (text.length <= max ? text : `${text.slice(0, max)}…`)

/**
 * 修订记录（issue_history）按时间倒序，和上一条快照比较得出变更字段。
 * 服务端的 HistoryEntry 是 PascalCase（CommitHash / Committer / CommitDate / Issue），
 * 这里同时兼容驼峰，避免 CLI 与 web 两侧字段风格不同时静默丢数据。
 */
export function historyRows(history) {
  const pick = (entry, pascal, camel, fallback = null) =>
    entry?.[pascal] ?? entry?.[camel] ?? fallback

  const rows = []
  for (let index = 0; index < history.length; index += 1) {
    const entry = history[index]
    const current = pick(entry, 'Issue', 'issue', {}) ?? {}
    const older = pick(history[index + 1], 'Issue', 'issue', null)
    const changes = []

    if (older) {
      for (const [key, label] of diffFields) {
        const before = flat(older[key])
        const after = flat(current[key])
        if (before === after) continue
        changes.push({
          field: label,
          old: shortText(before),
          new: shortText(after)
        })
      }
    }

    const statusChanged = changes.some((change) => change.field === '状态')
    const badge = !older
      ? 'Created'
      : statusChanged
        ? current.status === 'closed'
          ? 'Closed'
          : 'Status'
        : changes.length > 0
          ? 'Updated'
          : 'Saved'

    rows.push({
      badge,
      actor: pick(entry, 'Committer', 'committer', '') || 'unknown',
      at: pick(entry, 'CommitDate', 'commitDate', '') || '',
      changes
    })
  }
  return rows
}
