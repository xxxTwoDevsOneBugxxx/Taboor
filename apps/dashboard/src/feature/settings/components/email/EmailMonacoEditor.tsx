import { Suspense, lazy, useEffect, useRef } from 'react'
import type { Monaco } from '@monaco-editor/react'
import type { IDisposable, Position, editor } from 'monaco-editor'
import type {
  EmailValidationIssue,
  EmailVariableContract,
} from '../../types/platform-settings.types'

let monacoConfigured = false

async function loadMonacoReact() {
  if (typeof window !== 'undefined' && !(window as unknown as { MonacoEnvironment?: unknown }).MonacoEnvironment) {
    const [
      { default: EditorWorker },
      { default: HtmlWorker },
      { default: CssWorker },
    ] = await Promise.all([
      import('monaco-editor/esm/vs/editor/editor.worker?worker'),
      import('monaco-editor/esm/vs/language/html/html.worker?worker'),
      import('monaco-editor/esm/vs/language/css/css.worker?worker'),
    ])
    ;(window as unknown as { MonacoEnvironment?: unknown }).MonacoEnvironment = {
      getWorker(_moduleId: string, label: string) {
        if (label === 'html' || label === 'handlebars' || label === 'razor') {
          return new HtmlWorker()
        }
        if (label === 'css' || label === 'scss' || label === 'less') {
          return new CssWorker()
        }
        return new EditorWorker()
      },
    }
  }

  const [reactMonaco, monaco] = await Promise.all([
    import('@monaco-editor/react'),
    import('monaco-editor'),
  ])
  if (!monacoConfigured) {
    reactMonaco.loader.config({ monaco })
    monacoConfigured = true
  }
  return reactMonaco
}

const LazyMonacoEditor = lazy(() =>
  loadMonacoReact().then((mod) => ({ default: mod.Editor })),
)

const LazyMonacoDiffEditor = lazy(() =>
  loadMonacoReact().then((mod) => ({ default: mod.DiffEditor })),
)

interface EmailMonacoEditorProps {
  value: string
  variables: EmailVariableContract[]
  issues?: EmailValidationIssue[]
  readOnly?: boolean
  height?: string
  onChange: (next: string) => void
  onEditorReady?: (insertFn: (snippet: string) => void) => void
  onRevealReady?: (revealFn: (lineNumber: number, columnNumber?: number) => void) => void
}

export function EmailMonacoEditor({
  value,
  variables,
  issues = [],
  readOnly = false,
  height = '440px',
  onChange,
  onEditorReady,
  onRevealReady,
}: EmailMonacoEditorProps) {
  const editorRef = useRef<editor.IStandaloneCodeEditor | null>(null)
  const monacoRef = useRef<Monaco | null>(null)
  const disposableRef = useRef<IDisposable[]>([])

  useEffect(() => {
    const monacoApi = monacoRef.current
    const ed = editorRef.current
    if (!monacoApi || !ed) return

    const model = ed.getModel()
    if (!model) return

    const markers: editor.IMarkerData[] = issues.map((issue) => ({
      severity:
        issue.severity === 'Error' || issue.severity === 1
          ? monacoApi.MarkerSeverity.Error
          : monacoApi.MarkerSeverity.Warning,
      message: issue.message,
      startLineNumber: issue.lineNumber ?? 1,
      startColumn: issue.columnNumber ?? 1,
      endLineNumber: issue.lineNumber ?? 1,
      endColumn: (issue.columnNumber ?? 1) + 4,
    }))

    monacoApi.editor.setModelMarkers(model, 'taboor-email-validator', markers)
  }, [issues, value])

  useEffect(() => {
    return () => {
      disposableRef.current.forEach((d) => d.dispose())
      disposableRef.current = []
    }
  }, [])

  const handleMount = (
    ed: editor.IStandaloneCodeEditor,
    monacoApi: Monaco,
  ) => {
    editorRef.current = ed
    monacoRef.current = monacoApi

    disposableRef.current.forEach((d) => d.dispose())
    disposableRef.current = []

    const completionDisposable =
      monacoApi.languages.registerCompletionItemProvider('html', {
        triggerCharacters: ['{'],
        provideCompletionItems: (
          model: editor.ITextModel,
          position: Position,
        ) => {
          const textUntil = model.getValueInRange({
            startLineNumber: position.lineNumber,
            startColumn: 1,
            endLineNumber: position.lineNumber,
            endColumn: position.column,
          })
          const match = textUntil.match(/\{\{([A-Za-z0-9_]*)$/)
          if (!match) {
            return { suggestions: [] }
          }

          const range = {
            startLineNumber: position.lineNumber,
            startColumn: position.column - match[0].length,
            endLineNumber: position.lineNumber,
            endColumn: position.column,
          }

          return {
            suggestions: variables.map((v) => ({
              label: `{{${v.name}}}`,
              kind: monacoApi.languages.CompletionItemKind.Variable,
              detail: `${v.required ? 'Required' : 'Optional'} · ${String(v.type)}`,
              documentation: v.description,
              insertText: `{{${v.name}}}`,
              range,
            })),
          }
        },
      })

    const hoverDisposable = monacoApi.languages.registerHoverProvider('html', {
      provideHover: (
        model: editor.ITextModel,
        position: Position,
      ) => {
        const line = model.getLineContent(position.lineNumber)
        const regex = /\{\{\s*([A-Za-z_][A-Za-z0-9_]*)\s*\}\}/g
        let m: RegExpExecArray | null
        while ((m = regex.exec(line)) !== null) {
          const start = m.index + 1
          const end = m.index + m[0].length + 1
          if (position.column >= start && position.column <= end) {
            const v = variables.find(
              (item) => item.name.toLowerCase() === m![1].toLowerCase(),
            )
            if (v) {
              return {
                contents: [
                  { value: `**\`{{${v.name}}}\`** (${v.required ? 'Required' : 'Optional'})` },
                  { value: v.description },
                ],
              }
            }
          }
        }
        return null
      },
    })

    disposableRef.current.push(completionDisposable, hoverDisposable)

    if (onEditorReady) {
      onEditorReady((snippet: string) => {
        const selection = ed.getSelection()
        if (selection) {
          ed.executeEdits('variable-insert', [
            { range: selection, text: snippet, forceMoveMarkers: true },
          ])
          ed.focus()
        }
      })
    }

    if (onRevealReady) {
      onRevealReady((lineNumber: number, columnNumber = 1) => {
        ed.revealLineInCenter(lineNumber)
        ed.setPosition({ lineNumber, column: columnNumber })
        ed.focus()
      })
    }
  }

  return (
    <div
      dir="ltr"
      className="overflow-hidden rounded-lg border border-border/80 bg-background"
    >
      <Suspense
        fallback={
          <div className="flex h-[440px] items-center justify-center text-xs text-muted-foreground">
            Loading source editor...
          </div>
        }
      >
        <LazyMonacoEditor
          height={height}
          language="html"
          value={value}
          onChange={(val) => onChange(val ?? '')}
          onMount={handleMount}
          options={{
            readOnly,
            minimap: { enabled: false },
            fontSize: 13,
            wordWrap: 'on',
            lineNumbers: 'on',
            folding: true,
            bracketPairColorization: { enabled: true },
            automaticLayout: true,
            scrollBeyondLastLine: false,
            tabSize: 2,
          }}
        />
      </Suspense>
    </div>
  )
}

interface EmailMonacoDiffViewerProps {
  original: string
  modified: string
  height?: string
}

export function EmailMonacoDiffViewer({
  original,
  modified,
  height = '360px',
}: EmailMonacoDiffViewerProps) {
  return (
    <div
      dir="ltr"
      className="overflow-hidden rounded-lg border border-border/80 bg-background"
    >
      <Suspense
        fallback={
          <div className="flex h-[360px] items-center justify-center text-xs text-muted-foreground">
            Loading diff viewer...
          </div>
        }
      >
        <LazyMonacoDiffEditor
          height={height}
          language="html"
          original={original}
          modified={modified}
          options={{
            readOnly: true,
            renderSideBySide: true,
            minimap: { enabled: false },
            wordWrap: 'on',
            automaticLayout: true,
          }}
        />
      </Suspense>
    </div>
  )
}
