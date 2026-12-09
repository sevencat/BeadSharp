<template>
  <div class="bd-tree-column">
    <div class="bd-tree-toolbar">
      <q-btn flat dense no-caps label="展开" @click="$emit('expand-all')" />
      <q-btn flat dense no-caps label="折叠" @click="$emit('collapse-all')" />
      <q-btn flat dense no-caps label="刷新" @click="$emit('refresh')" />
      <q-checkbox
        :model-value="includeClosed"
        dense
        size="sm"
        label="显示已关闭"
        class="bd-closed-toggle"
        @update:model-value="$emit('update:include-closed', $event)"
      />
      <q-space />
      <span v-if="loading" class="bd-tiny">加载中…</span>
    </div>

    <div class="bd-tree-panel">
      <div class="bd-tree-head">
        <span class="bd-muted">任务树</span>
        <span class="bd-tiny">共 {{ total }} 项</span>
      </div>

      <div class="bd-tree-scroll">
        <div
          v-for="row in rows"
          :key="row.issue.id"
          class="bd-tree-row"
          :class="{ 'is-selected': row.issue.id === selectedId }"
          :title="titleOf(row.issue)"
          @click="$emit('select', row.issue.id)"
        >
          <span class="bd-tree-indent" :style="{ width: `${row.depth * 18}px` }" />
          <span
            class="bd-tree-toggle"
            @click.stop="row.hasChildren && $emit('toggle', row.issue.id)"
          >{{ row.hasChildren ? (row.expanded ? '▾' : '▸') : '' }}</span>
          <span class="bd-glyph">{{ typeGlyph(row.issue) }}</span>
          <span
            class="bd-glyph q-ml-xs"
            :class="{
              'is-closed': row.issue.status === 'closed',
              'is-progress': row.issue.status === 'in_progress'
            }"
          >{{ statusGlyph(row.issue) }}</span>
          <span class="bd-tree-title">{{ row.issue.title || row.issue.id }}</span>
          <span class="bd-tree-progress">{{ progressOf(row.issue.id) }}</span>
          <span v-if="isComplete(row.issue.id)" class="bd-tree-check">✓</span>
        </div>

        <div v-if="rows.length === 0" class="bd-empty-hint">暂无任务</div>
      </div>

      <div class="bd-tree-footer">上次刷新 {{ lastLoaded }}</div>
    </div>
  </div>
</template>

<script setup>
import { statusGlyph, typeGlyph } from '../view'

const props = defineProps({
  rows: { type: Array, default: () => [] },
  progress: { type: Object, default: () => ({}) },
  total: { type: Number, default: 0 },
  lastLoaded: { type: String, default: '尚未加载' },
  selectedId: { type: String, default: '' },
  includeClosed: { type: Boolean, default: false },
  loading: { type: Boolean, default: false }
})

defineEmits(['select', 'toggle', 'expand-all', 'collapse-all', 'refresh', 'update:include-closed'])

function progressOf(id) {
  return props.progress[id]?.text ?? '0/1 · 0%'
}

function isComplete(id) {
  const item = props.progress[id]
  return Boolean(item && item.total > 0 && item.done === item.total)
}

function titleOf(issue) {
  const labels = (issue.labels ?? []).join(' / ') || '无标签'
  return `${issue.id} · ${issue.status} · ${labels}`
}
</script>

<style scoped>
.bd-tree-column {
  height: 100%;
  display: flex;
  flex-direction: column;
  background: var(--bd-bg);
  overflow: hidden;
}

.bd-tree-indent {
  flex: none;
}

.bd-closed-toggle {
  margin-left: 6px;
}

.bd-closed-toggle :deep(.q-checkbox__label) {
  font-size: 12px;
}

.bd-tree-column {
  min-width: 0;
}
</style>
