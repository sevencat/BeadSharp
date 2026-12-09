<template>
  <div v-if="!session" class="bd-login">
    <div class="bd-login-card">
      <div class="bd-login-brand">
        <div class="bd-logo">bds</div>
        <div>
          <div class="bd-title">bds server admin</div>
          <div class="bd-tiny">任务控制台</div>
        </div>
      </div>
      <div class="bd-login-hint">
        使用 bds 的账号登录（`bds-server --user 名称:密码` 创建的同一套账号）。
      </div>

      <q-form @submit.prevent="login">
        <q-input
          v-model="loginForm.user"
          label="用户名"
          dense
          outlined
          autofocus
          autocomplete="username"
          class="q-mb-sm"
        />
        <q-input
          v-model="loginForm.password"
          label="密码"
          type="password"
          dense
          outlined
          autocomplete="current-password"
          class="q-mb-md"
        />
        <div v-if="loginError" class="bd-login-error">{{ loginError }}</div>
        <q-btn
          type="submit"
          color="primary"
          class="full-width"
          :loading="loggingIn"
          label="登录"
          no-caps
        />
      </q-form>
    </div>
  </div>

  <div v-else class="bd-shell">
    <header class="bd-header">
      <div class="bd-logo">bds</div>
      <div class="bd-title bd-brand">bds server admin</div>

      <q-select
        v-if="projectOptions.length > 0"
        v-model="currentProject"
        :options="projectOptions"
        dense
        outlined
        emit-value
        map-options
        options-dense
        class="bd-project-select"
        @update:model-value="onProjectChanged"
      >
        <template #prepend>
          <q-icon name="dns" size="18px" />
        </template>
      </q-select>
      <q-btn
        v-else
        flat
        dense
        no-caps
        icon="create_new_folder"
        label="新建项目"
        @click="promptNewProject"
      />

      <button class="bd-link" type="button" :title="currentProjectPath" @click="refreshAll">
        <q-icon name="storage" size="15px" />
        <span class="bd-repo">bds://{{ currentProject }}</span>
      </button>

      <q-space />

      <q-btn flat dense no-caps icon="refresh" label="项目" @click="reloadProjects" />
      <q-btn
        unelevated
        dense
        no-caps
        color="primary"
        icon="add"
        label="新建"
        @click="newTaskOpen = true"
      />
      <q-btn flat dense no-caps icon="brightness_6" label="主题" @click="toggleTheme" />
      <q-btn flat dense no-caps icon="settings" label="设置" @click="settingsOpen = true" />
    </header>

    <div class="bd-main" :class="{ 'is-stacked': stacked }">
      <div class="bd-pane-left" :style="stacked ? null : { width: `${leftWidth}px` }">
        <TaskTree
          :rows="rows"
          :progress="progressById"
          :total="board.total"
          :last-loaded="lastLoadedText"
          :selected-id="selectedId"
          :include-closed="includeClosed"
          :loading="loading"
          @select="openIssue"
          @toggle="toggleExpand"
          @expand-all="expandAll"
          @collapse-all="collapseAll"
          @refresh="loadBoard"
          @update:include-closed="onIncludeClosedChanged"
        />
      </div>

      <div
        v-if="!stacked"
        class="bd-divider"
        :class="{ 'is-dragging': dragging }"
        @mousedown.prevent="startDrag"
      />

      <div class="bd-pane-right">
        <TaskDetail
          v-if="detail && detail.issue"
          :detail="detail"
          :issues-by-id="issuesById"
          :loading="detailLoading"
          @refresh="reloadDetail"
          @navigate="openIssue"
          @close-issue="closeIssue"
          @reopen-issue="reopenIssue"
          @archive="archiveIssue"
          @remove="deleteIssue"
          @comment="addComment"
        />
        <div v-else class="bd-detail-empty">
          <div class="bd-empty-glyph">◫</div>
          <div class="bd-muted">在左侧选择一个任务查看详情</div>
        </div>
      </div>
    </div>

    <footer class="bd-footer">
      <div>
        刷新 {{ lastLoadedText }} · {{ board.total }} 项
        <span v-if="loading" class="q-ml-sm">加载中…</span>
      </div>
      <div>{{ board.version ? `bds ${board.version}` : 'bds' }}</div>
    </footer>

    <NewTaskDialog
      v-model="newTaskOpen"
      :parent-id="selectedId"
      :saving="creating"
      @submit="createIssue"
    />

    <q-dialog v-model="settingsOpen">
      <q-card style="min-width: 330px">
        <q-card-section class="text-h6">会话</q-card-section>
        <q-card-section class="q-pt-none bd-secondary">
          <div>用户：{{ session.user }}</div>
          <div>项目：{{ currentProject }}</div>
          <div>数据库：{{ currentProjectPath }}</div>
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat no-caps label="关闭" v-close-popup />
          <q-btn color="negative" no-caps label="退出登录" @click="logout" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script setup>
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { Dark, Notify, useQuasar } from 'quasar'
import { api, UnauthorizedError } from './api'
import { buildTree, clockText, flattenTree, progressText } from './view'
import TaskTree from './components/TaskTree.vue'
import TaskDetail from './components/TaskDetail.vue'
import NewTaskDialog from './components/NewTaskDialog.vue'

const $q = useQuasar()

const session = ref(null)
const loginForm = reactive({ user: '', password: '' })
const loginError = ref('')
const loggingIn = ref(false)

const projects = ref([])
const currentProject = ref('')
const board = reactive({ issues: [], total: 0, version: '' })
const loading = ref(false)
const includeClosed = ref(false)
const lastLoadedText = ref('尚未加载')

const expandState = reactive(new Map())
const selectedId = ref('')
const detail = ref(null)
const detailLoading = ref(false)
const newTaskOpen = ref(false)
const creating = ref(false)
const settingsOpen = ref(false)

// 左树宽度：默认对齐桌面客户端的 460px 左右，窄视口（IDE 内嵌面板）自动改为上下堆叠。
const stacked = ref(false)
const dragging = ref(false)
const leftWidth = ref(Number(localStorage.getItem('bds-admin-left-width')) || 380)

/** 分栏拖动：像素宽度比百分比稳，窄屏时直接上下堆叠，避免两边都挤扁。 */
function startDrag(event) {
  dragging.value = true
  const startX = event.clientX
  const startWidth = leftWidth.value

  const move = (moveEvent) => {
    const next = startWidth + (moveEvent.clientX - startX)
    leftWidth.value = Math.max(240, Math.min(720, next))
  }

  const up = () => {
    dragging.value = false
    localStorage.setItem('bds-admin-left-width', String(leftWidth.value))
    window.removeEventListener('mousemove', move)
    window.removeEventListener('mouseup', up)
  }

  window.addEventListener('mousemove', move)
  window.addEventListener('mouseup', up)
}

function syncLayout() {
  stacked.value = window.innerWidth < 760
}

const projectOptions = computed(() =>
  projects.value.map((item) => ({ label: `${item.name} (${item.issues})`, value: item.name }))
)
const currentProjectPath = computed(
  () => projects.value.find((item) => item.name === currentProject.value)?.database ?? ''
)
const issuesById = computed(() => Object.fromEntries(board.issues.map((issue) => [issue.id, issue])))

const tree = computed(() => buildTree(board.issues))
const rows = computed(() =>
  flattenTree(tree.value, (id, depth) =>
    expandState.has(id) ? expandState.get(id) : depth === 0
  )
)
const progressById = computed(() => {
  const map = {}
  for (const issue of board.issues) map[issue.id] = progressText(tree.value, issue)
  return map
})

/** 任何一次请求遇到 401（会话过期 / 服务重启）都退回登录页。 */
async function guard(action) {
  try {
    return await action()
  } catch (error) {
    if (error instanceof UnauthorizedError) {
      session.value = null
      detail.value = null
      return null
    }
    Notify.create({ type: 'negative', message: error.message || String(error) })
    return null
  }
}

function applyTheme(theme) {
  Dark.set(theme === 'dark')
  localStorage.setItem('bds-admin-theme', theme)
}

function toggleTheme() {
  applyTheme(Dark.isActive ? 'light' : 'dark')
}

async function login() {
  loginError.value = ''
  loggingIn.value = true
  try {
    const result = await api.login(loginForm.user.trim(), loginForm.password)
    loginForm.password = ''
    await enterSession(result)
  } catch (error) {
    loginError.value = error.message || '登录失败'
  } finally {
    loggingIn.value = false
  }
}

async function enterSession(result) {
  session.value = result
  await reloadProjects()
}

async function reloadProjects() {
  const result = await guard(() => api.projects())
  if (!result) return

  projects.value = result.projects ?? []
  const remembered = localStorage.getItem(`bds-admin-project:${session.value?.user ?? ''}`)
  const allowed = projects.value.map((item) => item.name)

  if (!allowed.includes(currentProject.value)) {
    currentProject.value =
      (remembered && allowed.includes(remembered) && remembered) || allowed[0] || ''
  }
  if (currentProject.value) await loadBoard()
}

async function onProjectChanged(name) {
  if (!name) return
  currentProject.value = name
  localStorage.setItem(`bds-admin-project:${session.value?.user ?? ''}`, name)
  selectedId.value = ''
  detail.value = null
  expandState.clear()
  await loadBoard()
  await reloadProjects()
}

/** 下拉里输入了不存在的项目名：直接当作项目名用，服务器会按需创建。 */
function promptNewProject() {
  $q.dialog({
    title: '新建项目',
    message: '服务器会在 --root 下按需创建同名 .bdsharp 工作区。',
    prompt: { model: '', type: 'text', label: '项目名' },
    cancel: { label: '取消', flat: true },
    ok: { label: '创建', color: 'primary', unelevated: true }
  }).onOk((name) => {
    const trimmed = String(name ?? '').trim()
    if (trimmed) onProjectChanged(trimmed)
  })
}

async function loadBoard() {
  if (!currentProject.value) return
  loading.value = true
  try {
    const result = await guard(() => api.board(currentProject.value, includeClosed.value))
    if (!result) return

    board.issues = result.issues ?? []
    board.total = result.total ?? board.issues.length
    board.version = result.version ?? board.version
    lastLoadedText.value = clockText(new Date())

    // 刷新后保留选中高亮；任务已不存在时清空详情。
    if (selectedId.value && !board.issues.some((issue) => issue.id === selectedId.value)) {
      selectedId.value = ''
      detail.value = null
    }
  } finally {
    loading.value = false
  }
}

async function reloadDetail() {
  if (!selectedId.value) return
  detailLoading.value = true
  try {
    const result = await guard(() => api.issue(currentProject.value, selectedId.value))
    if (result) detail.value = result
  } finally {
    detailLoading.value = false
  }
}

async function openIssue(id) {
  selectedId.value = id
  detail.value = null
  await reloadDetail()
}

async function refreshAll() {
  await reloadProjects()
  await reloadDetail()
}

function onIncludeClosedChanged(value) {
  includeClosed.value = value
  expandState.clear()
  loadBoard()
}

function toggleExpand(id) {
  expandState.set(id, !(expandState.has(id) ? expandState.get(id) : true))
}

function expandAll() {
  for (const row of rows.value) expandState.set(row.issue.id, true)
}

function collapseAll() {
  for (const row of rows.value) expandState.set(row.issue.id, false)
}

async function createIssue(payload) {
  creating.value = true
  try {
    const result = await guard(() => api.create(currentProject.value, payload))
    if (!result) return

    newTaskOpen.value = false
    Notify.create({ type: 'positive', message: `已创建 ${result.id}` })
    await loadBoard()
    await openIssue(result.id)
  } finally {
    creating.value = false
  }
}

async function closeIssue(reason) {
  const result = await guard(() => api.close(currentProject.value, selectedId.value, reason))
  if (!result) return
  Notify.create({ type: 'positive', message: '任务已关闭' })
  await loadBoard()
  await reloadDetail()
}

async function reopenIssue() {
  await guard(() => api.reopen(currentProject.value, selectedId.value))
  await loadBoard()
  await reloadDetail()
}

async function archiveIssue() {
  await guard(() => api.archive(currentProject.value, selectedId.value))
  Notify.create({ type: 'positive', message: '任务已归档' })
  selectedId.value = ''
  detail.value = null
  await loadBoard()
}

async function deleteIssue() {
  await guard(() => api.remove(currentProject.value, selectedId.value))
  Notify.create({ type: 'warning', message: '任务已删除' })
  selectedId.value = ''
  detail.value = null
  await loadBoard()
}

async function addComment(text) {
  await guard(() => api.comment(currentProject.value, selectedId.value, text))
  await reloadDetail()
}

async function logout() {
  settingsOpen.value = false
  await api.logout().catch(() => {})
  session.value = null
  detail.value = null
  board.issues = []
  board.total = 0
}

onMounted(async () => {
  applyTheme(localStorage.getItem('bds-admin-theme') ?? 'light')
  syncLayout()
  window.addEventListener('resize', syncLayout)

  // 已有 cookie 时直接进入，省去一次手动登录。
  try {
    const existing = await api.session()
    if (existing?.ok) await enterSession(existing)
  } catch {
    // 未登录：保持登录页
  }
})

watch(session, (value) => {
  if (!value) loginForm.password = ''
})
</script>

<style scoped>
.bd-shell {
  height: 100%;
  display: flex;
  flex-direction: column;
  overflow: hidden;
  min-width: 0;
}

.bd-main {
  flex: 1;
  min-height: 0;
  min-width: 0;
  overflow: hidden;
  display: flex;
  flex-direction: row;
}

.bd-pane-left {
  flex: none;
  min-width: 0;
  height: 100%;
  overflow: hidden;
}

.bd-pane-right {
  flex: 1 1 auto;
  min-width: 0;
  height: 100%;
  overflow: hidden;
  background: var(--bd-panel);
  border-left: 1px solid var(--bd-border);
  display: flex;
}

.bd-divider {
  flex: none;
  width: 5px;
  cursor: col-resize;
  background: transparent;
  transition: background 120ms ease;
}

.bd-divider:hover,
.bd-divider.is-dragging {
  background: var(--bd-accent-soft);
}

/* 窄视口（IDE 内嵌面板 / 手机）：上下堆叠，避免左右都挤到看不见。 */
.bd-main.is-stacked {
  flex-direction: column;
}

.bd-main.is-stacked .bd-pane-left {
  width: 100% !important;
  height: 46%;
  border-bottom: 1px solid var(--bd-border);
}

.bd-main.is-stacked .bd-pane-right {
  border-left: 0;
  flex: 1 1 auto;
}

.bd-project-select {
  width: 220px;
  min-width: 130px;
  flex: 0 1 220px;
}

.bd-project-select :deep(.q-field__control) {
  height: 34px;
}

.bd-link {
  display: inline-flex;
  align-items: center;
  gap: 5px;
  border: 0;
  background: none;
  padding: 0;
  color: var(--bd-muted);
  cursor: pointer;
  min-width: 0;
  flex: 1 1 auto;
  overflow: hidden;
}

.bd-link:hover {
  color: var(--bd-accent);
}

.bd-detail-empty {
  height: 100%;
  display: flex;
  flex: 1;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 6px;
}

.bd-empty-glyph {
  font-size: 30px;
  color: var(--bd-border);
}

.bd-login-error {
  color: var(--bd-danger);
  font-size: 12.5px;
  margin-bottom: 10px;
}
</style>
