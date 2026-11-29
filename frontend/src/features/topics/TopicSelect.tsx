import * as Select from '@radix-ui/react-select'
import { useId } from 'react'
import { strings } from '../../strings'
import { useTopics } from './useTopics'

/** Radix Select items cannot have an empty value, so "all topics" has its own. */
const allTopics = 'all'

/** Chooses one exam topic, or all of them (`null`), from the current topics (F6). */
export function TopicSelect({
  topicId,
  onChange,
}: {
  topicId: string | null
  onChange: (topicId: string | null) => void
}) {
  const topics = useTopics()
  const labelId = useId()

  return (
    <div className="flex items-center gap-2">
      <span id={labelId} className="font-medium text-slate-900">
        {strings.topicSelect.label}
      </span>
      <Select.Root
        value={topicId ?? allTopics}
        onValueChange={(value) => onChange(value === allTopics ? null : value)}
      >
        <Select.Trigger
          aria-labelledby={labelId}
          className="inline-flex min-w-48 items-center justify-between gap-2 rounded-lg border border-slate-300 bg-white px-3 py-2 text-left text-slate-900 shadow-sm focus:border-indigo-500 focus:ring-2 focus:ring-indigo-200 focus:outline-none"
        >
          <Select.Value />
          <Select.Icon aria-hidden="true" className="text-slate-500">
            ▾
          </Select.Icon>
        </Select.Trigger>
        <Select.Portal>
          <Select.Content
            position="popper"
            sideOffset={4}
            className="z-50 max-h-72 min-w-(--radix-select-trigger-width) overflow-hidden rounded-lg border border-slate-200 bg-white shadow-lg"
          >
            <Select.Viewport className="p-1">
              <TopicItem value={allTopics}>{strings.topicSelect.all}</TopicItem>
              {topics.data?.map((topic) => (
                <TopicItem key={topic.id} value={topic.id}>
                  {topic.name}
                </TopicItem>
              ))}
            </Select.Viewport>
          </Select.Content>
        </Select.Portal>
      </Select.Root>
    </div>
  )
}

function TopicItem({ value, children }: { value: string; children: string }) {
  return (
    <Select.Item
      value={value}
      className="flex cursor-default items-center justify-between gap-4 rounded-md px-3 py-2 text-slate-900 outline-none select-none data-highlighted:bg-indigo-50 data-highlighted:text-indigo-900 data-[state=checked]:font-medium"
    >
      <Select.ItemText>{children}</Select.ItemText>
      <Select.ItemIndicator aria-hidden="true" className="text-indigo-600">
        ✓
      </Select.ItemIndicator>
    </Select.Item>
  )
}
