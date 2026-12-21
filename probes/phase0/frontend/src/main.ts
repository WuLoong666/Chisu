import { createApp, h, ref } from 'vue'
import './reader.css'

type PhotinoBridge = {
  sendMessage(message: string): void
  receiveMessage(handler: (message: string) => void): void
}

const bridge = (window as unknown as { external?: PhotinoBridge }).external
const status = ref('等待 C# 返回样例…')
const html = ref('')
const argumentsFound = ref<string[]>([])

createApp({
  setup() {
    return () => [
      h('p', { role: 'status' }, status.value),
      h('article', { innerHTML: html.value }),
      h('p', argumentsFound.value.length > 0
        ? '进程启动参数：' + argumentsFound.value.join('、')
        : '未收到进程启动参数。'),
    ]
  },
}).mount('#app')

if (!bridge?.sendMessage || !bridge.receiveMessage) {
  status.value = 'Vue 已加载，当前页面没有 Photino 消息桥。'
} else {
  bridge.receiveMessage((message) => {
    const response = JSON.parse(message) as { html: string; arguments: string[] }
    status.value = 'Vue ↔ C# 消息往返成功'
    html.value = response.html
    argumentsFound.value = response.arguments
  })
  bridge.sendMessage('load-sample')
}
