import * as DropdownMenu from '@radix-ui/react-dropdown-menu'
import { useId } from 'react'
import type { Topic } from '../../api/client'
import { strings } from '../../strings'

/**
 * A dropdown to choose any number of exam topics (F6). The closed trigger says how many are chosen; the menu stays
 * open while topics are toggled. `selected` keeps the order in which they were chosen.
 */
export function TopicMultiSelect({
  label,
  hideLabel = false,
  topics,
  selected,
  onChange,
}: {
  label: string
  hideLabel?: boolean
  topics: Topic[]
  selected: string[]
  onChange: (selected: string[]) => void
}) {
  const labelId = useId()
  const summary =
    selected.length === 0
      ? strings.topicMultiSelect.none
      : strings.topicMultiSelect.count(selected.length)

  return (
    <div className="flex flex-col gap-1">
      <span id={labelId} className={hideLabel ? 'sr-only' : 'text-sm font-medium text-slate-700'}>
        {label}
      </span>
      <DropdownMenu.Root>
        <DropdownMenu.Trigger
          aria-label={`${label}: ${summary}`}
          className="inline-flex min-w-48 items-center justify-between gap-2 rounded-md border border-slate-300 bg-white px-3 py-2 text-left text-sm text-slate-900 shadow-sm focus:border-indigo-500 focus:ring-2 focus:ring-indigo-200 focus:outline-none"
        >
          {summary}
          <span aria-hidden="true" className="text-slate-500">
            ▾
          </span>
        </DropdownMenu.Trigger>
        <DropdownMenu.Portal>
          <DropdownMenu.Content
            aria-labelledby={labelId}
            align="start"
            sideOffset={4}
            className="z-50 max-h-72 min-w-(--radix-dropdown-menu-trigger-width) overflow-y-auto rounded-lg border border-slate-200 bg-white p-1 shadow-lg"
          >
            {topics.map((topic) => (
              <DropdownMenu.CheckboxItem
                key={topic.id}
                checked={selected.includes(topic.id)}
                // Keep the menu open so several topics can be chosen in one go.
                onSelect={(event) => event.preventDefault()}
                onCheckedChange={(checked) =>
                  onChange(
                    checked ? [...selected, topic.id] : selected.filter((id) => id !== topic.id),
                  )
                }
                className="flex cursor-default items-center justify-between gap-4 rounded-md px-3 py-2 text-sm text-slate-900 outline-none select-none data-highlighted:bg-indigo-50 data-highlighted:text-indigo-900 data-[state=checked]:font-medium"
              >
                {topic.name}
                <DropdownMenu.ItemIndicator aria-hidden="true" className="text-indigo-600">
                  ✓
                </DropdownMenu.ItemIndicator>
              </DropdownMenu.CheckboxItem>
            ))}
          </DropdownMenu.Content>
        </DropdownMenu.Portal>
      </DropdownMenu.Root>
    </div>
  )
}
