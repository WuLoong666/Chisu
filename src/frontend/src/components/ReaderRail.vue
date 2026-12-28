<script setup lang="ts">
import { List, X } from 'lucide-vue-next'

defineProps<{
  showSyntax: boolean
  showOutline: boolean
  headings: { id: string; title: string; level: number }[]
  currentHeading: string
  active: boolean
}>()
defineEmits<{ closeSyntax: []; jump: [id: string] }>()

const syntaxExamples = [
  ['标题', '井号后加空格，数量表示层级。', '# 一级标题\n## 二级标题'],
  ['强调', '用星号包住需要强调的文字。', '**粗体** 和 *斜体*'],
  ['删除线', '两侧各加两个波浪号。', '~~已删文字~~'],
  ['列表', '每项单独一行，用短横线或数字开头。', '- 梅花\n- 尺素\n\n1. 起草\n2. 校对'],
  ['任务', '方括号内留空格或填 x。', '- [ ] 待办\n- [x] 已完成'],
  ['引用', '在行首加大于号。', '> 驿寄梅花，鱼传尺素。'],
  ['链接', '方括号写名称，圆括号写地址。', '[阅读笔记](./笔记.md)'],
  ['图片', '在链接前加感叹号，路径相对当前文档。', '![梅花](./梅花.jpg)'],
  ['行内代码', '用一对反引号包住代码。', '`print(42)`'],
  ['代码块', '用三枚反引号围住多行代码，首行可标明语言。', '```python\nprint(42)\n```'],
  ['表格', '竖线分列，第二行分隔表头和内容。', '| 题目 | 作者 |\n| --- | --- |\n| 踏莎行 | 秦观 |'],
  ['数学公式', '行内公式用单个美元符号包围。', '$a^2 + b^2 = c^2$'],
]
</script>

<template>
  <div class="right-rail" :inert="!showSyntax && !showOutline">
    <aside :inert="!showSyntax" class="outline syntax-help" aria-label="Markdown 语法说明">
      <div class="outline-header">
        <strong>Markdown 语法</strong>
        <button class="icon-button" aria-label="关闭语法说明" title="关闭语法说明" @click="$emit('closeSyntax')"><X /></button>
      </div>
      <section v-for="[name, description, example] in syntaxExamples" :key="name">
        <strong>{{ name }}</strong>
        <p>{{ description }}</p>
        <pre><code>{{ example }}</code></pre>
      </section>
    </aside>
    <aside :inert="!showOutline" class="outline" aria-label="篇目">
      <div class="outline-header"><List /><strong>篇目</strong></div>
      <nav v-if="headings.length" class="outline-items" aria-label="章节目录">
        <button v-for="heading in headings" :key="heading.id" :class="{ current: heading.id === currentHeading }"
          :style="{ '--level': heading.level - 1 }" :aria-current="heading.id === currentHeading ? 'location' : undefined" @click="$emit('jump', heading.id)">{{ heading.title }}</button>
      </nav>
      <p v-else class="outline-empty">{{ active ? '本文没有章节标题' : '打开文档后显示章节' }}</p>
    </aside>
  </div>
</template>
