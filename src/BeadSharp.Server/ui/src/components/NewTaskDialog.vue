<template>
  <q-dialog :model-value="modelValue" @update:model-value="$emit('update:modelValue', $event)">
    <q-card style="width: 460px">
      <q-card-section class="text-h6">新建任务</q-card-section>

      <q-card-section class="q-pt-none q-gutter-sm">
        <q-input v-model="form.title" label="标题" dense outlined autofocus />
        <div class="row q-col-gutter-sm">
          <div class="col-6">
            <q-select v-model="form.type" :options="types" label="类型" dense outlined emit-value map-options />
          </div>
          <div class="col-6">
            <q-select
              v-model="form.priority"
              :options="priorities"
              label="优先级"
              dense
              outlined
              emit-value
              map-options
            />
          </div>
        </div>
        <q-input v-model="form.assignee" label="指派给（可空）" dense outlined />
        <q-input
          v-model="form.description"
          label="描述（可空）"
          type="textarea"
          autogrow
          dense
          outlined
        />
        <div v-if="parentId" class="bd-tiny">将作为 {{ parentId }} 的子任务创建</div>
      </q-card-section>

      <q-card-actions align="right">
        <q-btn flat no-caps label="取消" v-close-popup />
        <q-btn
          color="primary"
          no-caps
          label="创建"
          :loading="saving"
          :disable="!form.title.trim()"
          @click="submit"
        />
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<script setup>
import { reactive, watch } from 'vue'

const props = defineProps({
  modelValue: { type: Boolean, default: false },
  parentId: { type: String, default: '' },
  saving: { type: Boolean, default: false }
})

const emit = defineEmits(['update:modelValue', 'submit'])

const types = [
  { label: 'Task', value: 'task' },
  { label: 'Bug', value: 'bug' },
  { label: 'Feature', value: 'feature' },
  { label: 'Epic', value: 'epic' },
  { label: 'Chore', value: 'chore' }
]
const priorities = [0, 1, 2, 3, 4].map((value) => ({ label: `P${value}`, value }))

const form = reactive({ title: '', type: 'task', priority: 2, assignee: '', description: '' })

watch(
  () => props.modelValue,
  (open) => {
    if (open) {
      form.title = ''
      form.type = 'task'
      form.priority = 2
      form.assignee = ''
      form.description = ''
    }
  }
)

function submit() {
  const title = form.title.trim()
  if (!title) return
  emit('submit', {
    title,
    type: form.type,
    priority: form.priority,
    assignee: form.assignee.trim(),
    description: form.description,
    parent: props.parentId || null
  })
}
</script>
