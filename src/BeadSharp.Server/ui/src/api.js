const jsonHeaders = { 'Content-Type': 'application/json' }

export class UnauthorizedError extends Error {}

async function request(path, options = {}) {
  const response = await fetch(path, {
    credentials: 'same-origin',
    headers: options.body ? jsonHeaders : undefined,
    ...options
  })

  const text = await response.text()
  let data = null
  if (text) {
    try {
      data = JSON.parse(text)
    } catch {
      data = null
    }
  }

  if (response.status === 401) throw new UnauthorizedError(data?.error ?? '未登录')
  if (!response.ok) throw new Error(data?.error ?? `HTTP ${response.status}`)
  return data
}

const q = (value) => encodeURIComponent(value ?? '')
const project = (name, extra = '') => `project=${q(name)}${extra}`

export const api = {
  login: (user, password) =>
    request('/v1/session', { method: 'POST', body: JSON.stringify({ user, password }) }),
  session: () => request('/v1/session'),
  logout: () => request('/v1/session', { method: 'DELETE' }),

  projects: () => request('/v1/ui/projects'),
  board: (name, includeClosed) =>
    request(`/v1/ui/board?${project(name, `&include_closed=${includeClosed ? 'true' : 'false'}`)}`),
  issue: (name, id) => request(`/v1/ui/issue/${q(id)}?${project(name)}`),

  create: (name, payload) =>
    request(`/v1/ui/issues?${project(name)}`, { method: 'POST', body: JSON.stringify(payload) }),
  comment: (name, id, text) =>
    request(`/v1/ui/issue/${q(id)}/comment?${project(name)}`, {
      method: 'POST',
      body: JSON.stringify({ text })
    }),
  close: (name, id, reason) =>
    request(`/v1/ui/issue/${q(id)}/close?${project(name)}`, {
      method: 'POST',
      body: JSON.stringify({ reason })
    }),
  reopen: (name, id) => request(`/v1/ui/issue/${q(id)}/reopen?${project(name)}`, { method: 'POST' }),
  archive: (name, id) => request(`/v1/ui/issue/${q(id)}/archive?${project(name)}`, { method: 'POST' }),
  remove: (name, id) => request(`/v1/ui/issue/${q(id)}?${project(name)}`, { method: 'DELETE' })
}
