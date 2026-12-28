import { request } from '../src/bridge'
import type { ReaderDocument } from '../src/protocol'

// 仅由 vue-tsc 编译。若错误参数意外通过检查，未使用的 @ts-expect-error 会使测试失败。
export function checkProtocolTypes() {
  const read: Promise<ReaderDocument | null> = request('read', '/甲.md')
  // @ts-expect-error 未声明的命令
  request('readFile', '/甲.md')
  // @ts-expect-error 保存已有文档必须携带原版本
  request('saveDocument', { path: '/甲.md', source: '正文' })
  // @ts-expect-error 切换默认应用必须传入布尔值
  request('chooseMarkdownDefault', 1)
  // @ts-expect-error 初始化没有请求参数
  request('initialize', null)
  // @ts-expect-error 文件列表不能作为文档正文
  const invalid: Promise<string> = request('list', '/')
  return { read, invalid }
}
