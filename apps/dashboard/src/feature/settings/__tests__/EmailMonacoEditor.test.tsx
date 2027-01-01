import { render, screen, fireEvent, waitFor } from '@testing-library/react'
import { useEffect } from 'react'
import { describe, expect, it, vi } from 'vitest'
import {
  EmailMonacoDiffViewer,
  EmailMonacoEditor,
} from '../components/email/EmailMonacoEditor'

const captured = {
  completionProvider: null as null | {
    provideCompletionItems: (model: unknown, position: { lineNumber: number; column: number }) => {
      suggestions: Array<{ label: string; insertText: string }>
    }
  },
  hoverProvider: null as null | {
    provideHover: (model: unknown, position: { lineNumber: number; column: number }) => {
      contents: Array<{ value: string }>
    } | null
  },
  setModelMarkers: vi.fn(),
  executeEdits: vi.fn(),
  focus: vi.fn(),
  revealLineInCenter: vi.fn(),
  setPosition: vi.fn(),
  disposeCompletion: vi.fn(),
  disposeHover: vi.fn(),
}

vi.mock('monaco-editor/esm/vs/editor/editor.worker?worker', () => ({
  default: class MockWorker {},
}))
vi.mock('monaco-editor/esm/vs/language/html/html.worker?worker', () => ({
  default: class MockWorker {},
}))
vi.mock('monaco-editor/esm/vs/language/css/css.worker?worker', () => ({
  default: class MockWorker {},
}))
vi.mock('monaco-editor', () => ({
  editor: {},
  languages: {},
}))

vi.mock('@monaco-editor/react', () => {
  const MockEditor = ({
    value,
    onChange,
    onMount,
  }: {
    value: string
    onChange?: (value: string | undefined) => void
    onMount?: (editor: unknown, monaco: unknown) => void
  }) => {
    useEffect(() => {
      const fakeModel = {
        getValueInRange: ({ endColumn }: { endColumn: number }) =>
          value.slice(0, Math.max(0, endColumn - 1)),
        getLineContent: (lineNumber: number) => value.split('\n')[lineNumber - 1] ?? '',
      }
      const fakeEditor = {
        getModel: () => fakeModel,
        getSelection: () => ({
          startLineNumber: 1,
          startColumn: 1,
          endLineNumber: 1,
          endColumn: 1,
        }),
        executeEdits: captured.executeEdits,
        focus: captured.focus,
        revealLineInCenter: captured.revealLineInCenter,
        setPosition: captured.setPosition,
      }
      const fakeMonaco = {
        MarkerSeverity: { Error: 8, Warning: 4 },
        editor: {
          setModelMarkers: captured.setModelMarkers,
        },
        languages: {
          CompletionItemKind: { Variable: 5 },
          registerCompletionItemProvider: (
            _lang: string,
            provider: typeof captured.completionProvider,
          ) => {
            captured.completionProvider = provider
            return { dispose: captured.disposeCompletion }
          },
          registerHoverProvider: (
            _lang: string,
            provider: typeof captured.hoverProvider,
          ) => {
            captured.hoverProvider = provider
            return { dispose: captured.disposeHover }
          },
        },
      }
      onMount?.(fakeEditor, fakeMonaco)
    }, [onMount, value])

    return (
      <div>
        <textarea
          data-testid="monaco-mock-input"
          value={value}
          onChange={(e) => onChange?.(e.target.value)}
        />
        <button
          type="button"
          data-testid="monaco-clear-undefined"
          onClick={() => onChange?.(undefined)}
        />
      </div>
    )
  }

  const MockDiffEditor = ({
    original,
    modified,
  }: {
    original: string
    modified: string
  }) => (
    <div data-testid="monaco-diff-mock">
      {original} | {modified}
    </div>
  )

  return {
    default: MockEditor,
    Editor: MockEditor,
    DiffEditor: MockDiffEditor,
    loader: { config: vi.fn() },
  }
})

describe('EmailMonacoEditor', () => {
  it('registers autocomplete, hover, diagnostics, snippet insertion, reveal, and diff viewer', async () => {
    const onChange = vi.fn()
    let insertSnippet: ((snippet: string) => void) | undefined
    let revealLocation: ((line: number, col?: number) => void) | undefined

    const { rerender, unmount } = render(
      <EmailMonacoEditor
        value={'<p>Code: {{OtpCode}} {{Unknown}} {{Otp'}
        variables={[
          {
            name: 'OtpCode',
            description: 'One-time code',
            type: 'Text',
            required: true,
            isSensitive: true,
            sampleValue: '123456',
          },
        ]}
        issues={[
          {
            severity: 'Error',
            code: 'MISSING_VAR',
            message: 'Missing required variable',
            language: 'en',
            field: 'htmlEn',
            lineNumber: 1,
            columnNumber: 5,
            suggestedFix: null,
          },
          {
            severity: 'Warning',
            code: 'WARN_STYLE',
            message: 'Inline style recommended',
            language: 'en',
            field: 'htmlEn',
            lineNumber: null,
            columnNumber: null,
            suggestedFix: null,
          },
        ]}
        onChange={onChange}
        onEditorReady={(fn) => {
          insertSnippet = fn
        }}
        onRevealReady={(fn) => {
          revealLocation = fn
        }}
      />,
    )

    await waitFor(() => {
      expect(screen.getByTestId('monaco-mock-input')).toBeInTheDocument()
      expect(captured.completionProvider).not.toBeNull()
      expect(captured.hoverProvider).not.toBeNull()
    })

    // Re-render with updated issues so diagnostics effect runs after onMount populated refs
    rerender(
      <EmailMonacoEditor
        value={'<p>Code: {{OtpCode}} {{Unknown}} {{Otp'}
        variables={[
          {
            name: 'OtpCode',
            description: 'One-time code',
            type: 'Text',
            required: true,
            isSensitive: true,
            sampleValue: '123456',
          },
        ]}
        issues={[
          {
            severity: 'Error',
            code: 'MISSING_VAR',
            message: 'Missing required variable',
            language: 'en',
            field: 'htmlEn',
            lineNumber: 1,
            columnNumber: 5,
            suggestedFix: null,
          },
          {
            severity: 'Warning',
            code: 'WARN_STYLE',
            message: 'Inline style recommended',
            language: 'en',
            field: 'htmlEn',
            lineNumber: null,
            columnNumber: null,
            suggestedFix: null,
          },
        ]}
        onChange={onChange}
      />,
    )

    // Diagnostics markers mapped for Error and Warning
    await waitFor(() => {
      expect(captured.setModelMarkers).toHaveBeenCalledWith(
        expect.anything(),
        'taboor-email-validator',
        expect.arrayContaining([
          expect.objectContaining({ severity: 8, message: 'Missing required variable' }),
          expect.objectContaining({ severity: 4, message: 'Inline style recommended', startLineNumber: 1 }),
        ]),
      )
    })

    // Autocomplete when typing `{{Otp` vs non-placeholder text
    const model = {
      getValueInRange: ({ endColumn }: { endColumn: number }) =>
        '<p>Code: {{OtpCode}} {{Unknown}} {{Otp'.slice(0, endColumn - 1),
      getLineContent: () => '<p>Code: {{OtpCode}} {{Unknown}} {{Otp',
    }
    const suggestions = captured.completionProvider!.provideCompletionItems(model, {
      lineNumber: 1,
      column: 39,
    })
    expect(suggestions.suggestions.map((s) => s.label)).toEqual(['{{OtpCode}}'])

    const noSuggestions = captured.completionProvider!.provideCompletionItems(model, {
      lineNumber: 1,
      column: 4,
    })
    expect(noSuggestions.suggestions).toEqual([])

    // Hover on known variable vs unknown variable vs outside
    const hoverKnown = captured.hoverProvider!.provideHover(model, {
      lineNumber: 1,
      column: 12,
    })
    expect(hoverKnown?.contents[0].value).toContain('{{OtpCode}}')

    const hoverUnknown = captured.hoverProvider!.provideHover(model, {
      lineNumber: 1,
      column: 25,
    })
    expect(hoverUnknown).toBeNull()

    // Snippet insertion & reveal callbacks
    insertSnippet?.('{{OtpCode}}')
    expect(captured.executeEdits).toHaveBeenCalledWith(
      'variable-insert',
      expect.arrayContaining([expect.objectContaining({ text: '{{OtpCode}}' })]),
    )

    revealLocation?.(2, 4)
    expect(captured.revealLineInCenter).toHaveBeenCalledWith(2)
    expect(captured.setPosition).toHaveBeenCalledWith({ lineNumber: 2, column: 4 })

    // onChange & undefined fallback
    fireEvent.change(screen.getByTestId('monaco-mock-input'), {
      target: { value: '<p>Updated</p>' },
    })
    expect(onChange).toHaveBeenCalledWith('<p>Updated</p>')
    fireEvent.click(screen.getByTestId('monaco-clear-undefined'))
    expect(onChange).toHaveBeenCalledWith('')

    unmount()
    expect(captured.disposeCompletion).toHaveBeenCalled()
    expect(captured.disposeHover).toHaveBeenCalled()

    // Diff viewer
    render(<EmailMonacoDiffViewer original="<p>Old</p>" modified="<p>New</p>" />)
    expect(await screen.findByTestId('monaco-diff-mock')).toHaveTextContent('<p>Old</p> | <p>New</p>')
  })
})
