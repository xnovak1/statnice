import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { describe, expect, it } from 'vitest'
import { algebra, graphs, logic } from '../../test/topicHandlers'
import { TopicMultiSelect } from './TopicMultiSelect'

function Harness({ initial = [] as string[] }) {
  const [selected, setSelected] = useState(initial)
  return (
    <TopicMultiSelect
      label="Témata dokumentu"
      topics={[algebra, graphs, logic]}
      selected={selected}
      onChange={setSelected}
    />
  )
}

describe('TopicMultiSelect', () => {
  it.each([
    [[], 'Bez témat'],
    [[algebra.id], '1 téma'],
    [[algebra.id, graphs.id], '2 témata'],
    [[algebra.id, graphs.id, logic.id], '3 témata'],
  ])('shows how many topics are selected (%j)', (initial, summary) => {
    render(<Harness initial={initial} />)

    expect(screen.getByRole('button', { name: /Témata dokumentu/ })).toHaveTextContent(summary)
  })

  it('uses the Czech plural for five or more topics', () => {
    const many = Array.from({ length: 5 }, (_, i) => `id-${i}`)
    render(
      <TopicMultiSelect
        label="Témata"
        topics={many.map((id) => ({ id, name: id }))}
        selected={many}
        onChange={() => {}}
      />,
    )

    expect(screen.getByRole('button', { name: /Témata/ })).toHaveTextContent('5 témat')
  })

  it('toggles topics and stays open while the admin chooses several', async () => {
    const user = userEvent.setup()
    render(<Harness />)

    await user.click(screen.getByRole('button', { name: /Témata dokumentu/ }))
    await user.click(screen.getByRole('menuitemcheckbox', { name: 'Logika' }))
    await user.click(screen.getByRole('menuitemcheckbox', { name: 'Algebra' }))

    expect(screen.getByRole('menuitemcheckbox', { name: 'Logika' })).toBeChecked()
    expect(screen.getByRole('menuitemcheckbox', { name: 'Algebra' })).toBeChecked()
    expect(screen.getByRole('menuitemcheckbox', { name: 'Grafy' })).not.toBeChecked()
    // Radix hides the rest of the page from assistive technology while the menu is open.
    expect(
      screen.getByRole('button', { name: /Témata dokumentu/, hidden: true }),
    ).toHaveTextContent('2 témata')

    await user.click(screen.getByRole('menuitemcheckbox', { name: 'Logika' }))

    expect(screen.getByRole('menuitemcheckbox', { name: 'Logika' })).not.toBeChecked()
  })

  it('closes with Escape and keeps the selection', async () => {
    const user = userEvent.setup()
    render(<Harness />)

    await user.click(screen.getByRole('button', { name: /Témata dokumentu/ }))
    await user.click(screen.getByRole('menuitemcheckbox', { name: 'Grafy' }))
    await user.keyboard('{Escape}')

    expect(screen.queryByRole('menu')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Témata dokumentu/ })).toHaveTextContent('1 téma')
  })
})
