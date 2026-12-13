import { loginLocation, safeRedirectPath } from '~~/shared/utils/login-redirect'

/**
 * Gate every route behind the operator session. Unauthenticated visitors are
 * bounced to `/login?redirect=<the page they asked for>`; an
 * already-authenticated visitor hitting `/login` is sent on to that redirect
 * (sanitised, `/` by default) so the login page never shows once signed in.
 */
export default defineNuxtRouteMiddleware((to) => {
  const { loggedIn } = useUserSession()

  if (to.path === '/login') {
    if (loggedIn.value) {
      return navigateTo(safeRedirectPath(to.query.redirect))
    }
    return
  }

  if (!loggedIn.value) {
    return navigateTo(loginLocation(to.fullPath))
  }
})
