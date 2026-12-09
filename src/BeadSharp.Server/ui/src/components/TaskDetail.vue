<template>
  <div class="bd-detail">
    <div class="bd-detail-head">
      <div class="bd-detail-title">{{ issue.title || issue.id }}</div>

      <div class="bd-detail-meta">
        <span>👤 Owner</span>
        <span class="bd-secondary">{{ ownerText }}</span>
        <span class="bd-split">·</span>
        <span class="bd-secondary">{{ typeLabel(issue.issue_type) }}</span>
        <span v-if="issue.created_by" class="bd-tiny">by {{ issue.created_by }}</span>
        <span v-if="isArchived" class="bd-tiny bd-warn">已归档</span>

        <span class="bd-right">
          <span><span class="bd-tiny">Status </span>{{ statusLabel(issue.status) }}</span>
          <span><span class="bd-tiny">Priority </span>{{ priorityLabel(issue.priority) }}</span>
          <span><span class="bd-tiny">Assignee </span>{{ issue.assignee || '未指派' }}</span>
        </span>
      </div>

      <div class="bd-tiny bd-detail-subtitle">{{ metaText }}</div>
    </div>

    <div class="bd-detail-body">
      <div v-if="children.length > 0" class="bd-block">
        <div class="bd-row-between">
          <span class="bd-muted">子任务进度</span>
          <span class="bd-tiny">{{ closedChildren }} / {{ children.length }}</span>
        </div>
        <q-linear-progress
          :value="children.length ? closedChildren / children.length : 0"
          size="6px"
          rounded
          color="primary"
          track-color="grey-3"
          class="q-mt-xs"
        />
      </div>

      <div class="bd-block">
        <div class="bd-section">DESCRIPTION</div>
        <div v-if="issue.description" class="bd-body-text">{{ issue.description }}</div>
        <div v-else class="bd-empty-hint">＋ 还没有描述</div>
      </div>

      <div class="bd-block">
        <div class="bd-section">CHANGE HISTORY ({{ history.length }})</div>
        <div v-if="history.length === 0" class="bd-empty-hint">暂无变更记录</div>
        <div v-else class="bd-history">
          <div v-for="(row, index) in history" :key="index" class="bd-history-row">
            <span><span class="bd-badge">{{ row.badge }}</span></span>
            <div>
              <div v-if="row.changes.length === 0" class="bd-change bd-muted">
                {{ row.badge === 'Created' ? '创建了任务' : '无字段变化' }}
              </div>
              <div v-for="change in row.changes" :key="change.field" class="bd-change">
                <span class="bd-muted">{{ change.field }}</span>
                <span v-if="change.old" class="bd-old">{{ change.old }}</span>
                <span v-if="change.old && change.new">→</span>
                <span v-if="change.new">{{ change.new }}</span>
              </div>
            </div>
            <span class="bd-tiny bd-right-text">{{ row.actor }}</span>
            <span class="bd-tiny bd-right-text">{{ shortTime(row.at) }}</span>
          </div>
        </div>

        <div v-if="issue.close_reason" class="bd-close-reason">
          <div class="bd-tiny">关闭原因</div>
          <div class="bd-body-text">{{ issue.close_reason }}</div>
        </div>
      </div>

      <div class="bd-block">
        <div class="bd-section">DESIGN</div>
        <div v-if="issue.design" class="bd-body-text">{{ issue.design }}</div>
        <div v-else class="bd-empty-hint">＋ 还没有设计说明</div>
      </div>

      <div class="bd-block">
        <div class="bd-section">ACCEPTANCE CRITERIA</div>
        <div v-if="issue.acceptance_criteria" class="bd-body-text">{{ issue.acceptance_criteria }}</div>
        <div v-else class="bd-empty-hint">＋ 还没有验收标准</div>
      </div>

      <div v-if="parentId" class="bd-block">
        <div class="bd-section">PARENT</div>
        <q-btn flat dense no-caps color="primary" :label="parentId" @click="$emit('navigate', parentId)" />
      </div>

      <div class="bd-block">
        <div class="bd-section">DEPENDENCIES</div>
        <div v-if="dependsOn.length === 0 && related.length === 0" class="bd-empty-hint">
          没有依赖或关联
        </div>

        <template v-if="dependsOn.length > 0">
          <div class="bd-muted q-mt-xs">Depends On</div>
          <div v-for="dep in dependsOn" :key="dep.depends_on_id" class="bd-dep-row">
            <span class="bd-dep-status" :class="statusClass(dep)">{{ dependsOnStatus(dep) }}</span>
            <a class="bd-dep-title" @click="$emit('navigate', dep.depends_on_id)">{{ depHeading(dep) }}</a>
          </div>
        </template>

        <template v-if="related.length > 0">
          <div class="bd-muted q-mt-sm">Related</div>
          <div v-for="dep in related" :key="dep.depends_on_id" class="bd-dep-row">
            <span class="bd-dep-status" :class="statusClass(dep)">{{ dependsOnStatus(dep) }}</span>
            <a class="bd-dep-title" @click="$emit('navigate', dep.depends_on_id)">{{ depHeading(dep) }}</a>
          </div>
        </template>
      </div>

      <div class="bd-block">
        <div class="bd-section">COMMENTS ({{ comments.length }})</div>
        <div v-if="comments.length === 0" class="bd-empty-hint">还没有评论</div>
        <div v-for="comment in comments" :key="comment.id" class="bd-comment">
          <div class="bd-tiny">{{ comment.author || 'unknown' }} · {{ shortTime(comment.created_at) }}</div>
          <div class="bd-body-text">{{ comment.text }}</div>
        </div>

        <q-input
          v-model="commentText"
          type="textarea"
          autogrow
          dense
          outlined
          placeholder="写评论…"
          class="q-mt-sm"
          @keydown.ctrl.enter.prevent="submitComment"
        />
        <div class="bd-row-end q-mt-xs">
          <q-btn
            dense
            no-caps
            color="primary"
            label="评论"
            :disable="!commentText.trim()"
            @click="submitComment"
          />
        </div>
      </div>
    </div>

    <div class="bd-detail-footer">
      <q-btn
        v-if="!isClosedIssue"
        outline
        dense
        no-caps
        label="关闭"
        @click="promptClose"
      />
      <q-btn v-else outline dense no-caps label="重开" @click="$emit('reopen-issue')" />
      <q-btn
        v-if="!isArchived"
        outline
        dense
        no-caps
        label="归档"
        @click="confirmArchive"
      />
      <q-btn outline dense no-caps color="negative" label="删除" @click="confirmDelete" />
      <q-space />
      <q-btn flat dense no-caps icon="refresh" label="重新加载" @click="$emit('refresh')" />
    </div>
  </div>
</template>

<script setup>
import { computed, ref, watch } from 'vue'
import { useQuasar } from 'quasar'
import {
  historyRows,
  isClosed,
  parentIdOf,
  priorityLabel,
  relativeTime,
  statusLabel,
  typeLabel
} from '../view'

const props = defineProps({
  detail: { type: Object, required: true },
  issuesById: { type: Object, default: () => ({}) },
  loading: { type: Boolean, default: false }
})

const emit = defineEmits(['refresh', 'navigate', 'close-issue', 'reopen-issue', 'archive', 'remove', 'comment'])
const $q = useQuasar()

const commentText = ref('')
const issue = computed(() => props.detail.issue ?? {})
const comments = computed(() => props.detail.comments ?? [])
const children = computed(() => props.detail.children ?? [])
const history = computed(() => historyRows(props.detail.history ?? []))

const isClosedIssue = computed(() => isClosed(issue.value))
const isArchived = computed(() => (issue.value.labels ?? []).includes('archived'))
const ownerText = computed(() => issue.value.owner || '未指派')
const parentId = computed(() => parentIdOf(issue.value))
const closedChildren = computed(() => children.value.filter((child) => isClosed(child)).length)

const metaText = computed(() => {
  const labels = (issue.value.labels ?? []).join(' / ') || '无标签'
  return `${issue.value.id} · 创建于 ${relativeTime(issue.value.created_at)} · 更新 ${relativeTime(
    issue.value.updated_at
  )} · ${labels}`
})

const blockingTypes = new Set(['blocks', 'conditional-blocks', 'waits-for'])
const dependencies = computed(() => (issue.value.dependencies ?? []).filter((dep) => dep.type !== 'parent-child'))
const dependsOn = computed(() => dependencies.value.filter((dep) => blockingTypes.has(dep.type)))
const related = computed(() => dependencies.value.filter((dep) => !blockingTypes.has(dep.type)))

function targetOf(dep) {
  return props.issuesById[dep.depends_on_id]
}

function depHeading(dep) {
  const target = targetOf(dep)
  return target?.title ? `${dep.depends_on_id}: ${target.title}` : dep.depends_on_id
}

function dependsOnStatus(dep) {
  const target = targetOf(dep)
  return target ? statusLabel(target.status) : '未知'
}

function statusClass(dep) {
  const status = targetOf(dep)?.status
  return {
    'is-closed': status === 'closed',
    'is-wip': status === 'in_progress',
    'is-blocked': status === 'blocked'
  }
}

function shortTime(value) {
  if (!value) return '—'
  const at = new Date(value)
  if (Number.isNaN(at.getTime())) return '—'
  const pad = (n) => String(n).padStart(2, '0')
  return `${pad(at.getMonth() + 1)}-${pad(at.getDate())} ${pad(at.getHours())}:${pad(at.getMinutes())}`
}

function submitComment() {
  const text = commentText.value.trim()
  if (!text) return
  commentText.value = ''
  emit('comment', text)
}

function promptClose() {
  $q.dialog({
    title: '关闭任务',
    message: '填写关闭原因（会记录到变更历史）',
    prompt: { model: 'done from web ui', type: 'text' },
    cancel: { label: '取消', flat: true },
    ok: { label: '关闭', color: 'primary', unelevated: true }
  }).onOk((reason) => emit('close-issue', reason || 'closed from web ui'))
}

function confirmArchive() {
  $q.dialog({
    title: '归档任务',
    message: '归档 = 关闭并打上 archived 标签，之后默认不在任务树里显示。',
    cancel: { label: '取消', flat: true },
    ok: { label: '归档', color: 'primary', unelevated: true }
  }).onOk(() => emit('archive'))
}

function confirmDelete() {
  $q.dialog({
    title: '删除任务',
    message: `确定删除 ${issue.value.id}？此操作不可撤销。`,
    cancel: { label: '取消', flat: true },
    ok: { label: '删除', color: 'negative', unelevated: true }
  }).onOk(() => emit('remove'))
}

watch(
  () => props.detail?.issue?.id,
  () => {
    commentText.value = ''
  }
)
</script>

<style scoped>
.bd-detail-head {
  flex: none;
}

.bd-detail-subtitle {
  margin-top: 6px;
}

.bd-right-text {
  text-align: right;
}

.bd-row-between {
  display: flex;
  align-items: baseline;
  justify-content: space-between;
}

.bd-row-end {
  display: flex;
  justify-content: flex-end;
}

.bd-warn {
  color: var(--bd-warning, #c98a1b);
}

.bd-close-reason {
  margin-top: 8px;
  background: var(--bd-panel-alt);
  border-radius: 6px;
  padding: 8px 10px;
}

.bd-dep-title {
  color: var(--bd-text);
  cursor: pointer;
  text-decoration: none;
}

.bd-dep-title:hover {
  color: var(--bd-accent);
  text-decoration: underline;
}

.bd-comment {
  background: var(--bd-panel-alt);
  border-radius: 6px;
  padding: 8px 10px;
  margin-bottom: 6px;
}
</style>
