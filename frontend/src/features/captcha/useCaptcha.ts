import { useCallback, useEffect, useState } from 'react'
import { useCurrentUser } from '../auth/useAuth'
import { createCaptcha } from './captcha'

/**
 * The CAPTCHA for a page whose requests require one (L2): a visitor's solution is prepared as soon as the page opens
 * and after each request. The logged-in admin needs none, so their requests are sent without one.
 * `send` calls `request` with the solution (`undefined` for the admin); see {@link createCaptcha}.
 */
export function useCaptcha() {
  const { data: user } = useCurrentUser()
  const [captcha] = useState(createCaptcha)
  const isAdmin = user?.isAuthenticated === true
  const isVisitor = user?.isAuthenticated === false

  useEffect(() => {
    if (isVisitor) captcha.prepare()
  }, [captcha, isVisitor])

  const send = useCallback(
    <T>(request: (solution: string | undefined) => Promise<T>): Promise<T> =>
      isAdmin ? request(undefined) : captcha.send(request),
    [captcha, isAdmin],
  )

  return { send }
}
