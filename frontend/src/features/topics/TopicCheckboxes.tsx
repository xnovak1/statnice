import type { Topic } from '../../api/client'

/** Checkboxes to choose exam topics; `selected` keeps the order in which they were chosen. */
export function TopicCheckboxes({
  legend,
  hideLegend = false,
  topics,
  selected,
  onChange,
}: {
  legend: string
  hideLegend?: boolean
  topics: Topic[]
  selected: string[]
  onChange: (selected: string[]) => void
}) {
  return (
    <fieldset className="flex flex-col gap-2">
      <legend className={hideLegend ? 'sr-only' : 'mb-1 text-sm font-medium text-slate-700'}>
        {legend}
      </legend>
      <div className="flex flex-wrap gap-x-4 gap-y-2">
        {topics.map((topic) => (
          <label key={topic.id} className="flex items-center gap-2 text-sm text-slate-800">
            <input
              type="checkbox"
              checked={selected.includes(topic.id)}
              onChange={(event) =>
                onChange(
                  event.target.checked
                    ? [...selected, topic.id]
                    : selected.filter((id) => id !== topic.id),
                )
              }
              className="size-4 rounded border-slate-300"
            />
            {topic.name}
          </label>
        ))}
      </div>
    </fieldset>
  )
}
