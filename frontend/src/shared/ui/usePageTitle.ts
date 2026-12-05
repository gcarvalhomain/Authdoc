import { useEffect } from 'react'

const appName = 'Authdoc'

// Sets the text of the browser tab, for example "My documents · Authdoc".
// The tab, the history and a screen reader then tell the pages apart.
// Without a title (the home page), the tab shows only the app name.
// Every page calls it, so each one replaces the title of the page before.
export function usePageTitle(title?: string) {
  useEffect(() => {
    document.title = title ? `${title} · ${appName}` : appName
  }, [title])
}
