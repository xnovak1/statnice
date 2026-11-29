import type { Topic } from '../../api/client'
import { strings } from '../../strings'

/** A document's exam topics as small tags, or a note that it has none. */
export function TopicTags({ topics }: { topics: Topic[] }) {
  if (topics.length === 0) {
    return <span className="text-slate-400">{strings.documents.noTopics}</span>
  }
  return (
    <ul aria-label={strings.documents.topics} className="flex flex-wrap gap-1">
      {topics.map((topic) => (
        <li
          key={topic.id}
          className="rounded-full bg-indigo-50 px-2 py-0.5 text-xs font-medium text-indigo-800"
        >
          {topic.name}
        </li>
      ))}
    </ul>
  )
}
