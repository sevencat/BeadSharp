// 构建后处理：把单文件 dist/index.html 压成 gzip 写到 ../WebUI/index.html.gz，
// csproj 再把它作为 EmbeddedResource 内嵌进 bds-server，发布产物里不需要 WebUI 目录。
import { gzipSync } from 'node:zlib'
import { mkdirSync, readFileSync, writeFileSync, existsSync, statSync } from 'node:fs'
import { dirname, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const here = dirname(fileURLToPath(import.meta.url))
const projectRoot = resolve(here, '..')

const source = resolve(projectRoot, 'dist/index.html')
const targetDir = resolve(projectRoot, '../WebUI')
const target = resolve(targetDir, 'index.html.gz')

const kb = (bytes) => `${(bytes / 1024).toFixed(1)} KB`

if (!existsSync(source)) {
  console.error(`[postbuild] 找不到构建产物：${source}`)
  process.exit(1)
}

const html = readFileSync(source)
mkdirSync(targetDir, { recursive: true })
writeFileSync(target, gzipSync(html, { level: 9 }))

console.log(`[postbuild] index.html  ${kb(html.length)}（仅参与压缩，不落盘）`)
console.log(`[postbuild] index.html.gz ${kb(statSync(target).size)} -> ${target}`)
