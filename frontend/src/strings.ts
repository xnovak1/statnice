/** All user-facing texts. The app is Czech only (F5), so there is no i18n library. */
export const strings = {
  appName: 'Statnice',
  tagline: 'Studijní asistent ke státnicím',
  status: {
    heading: 'Stav systému',
    database: 'Databáze',
    loading: 'Načítám stav…',
    loadFailed: 'Stav systému se nepodařilo načíst.',
    ready: (pgvectorVersion: string) => `Připravena (pgvector ${pgvectorVersion})`,
    missingPgvector: 'Chybí rozšíření pgvector',
    unavailable: 'Nedostupná',
  },
  auth: {
    logInHeading: 'Přihlášení správce',
    userName: 'Uživatelské jméno',
    password: 'Heslo',
    logIn: 'Přihlásit se',
    loggingIn: 'Přihlašuji…',
    // One message for every rejected log-in: it must not reveal which field was wrong, nor a lockout.
    rejected:
      'Nesprávné uživatelské jméno nebo heslo. Po několika neúspěšných pokusech se přihlášení na čas zablokuje.',
    failed: 'Přihlášení se nezdařilo. Zkuste to prosím znovu.',
    account: (userName: string) => `Účet: ${userName}`,
    logOut: 'Odhlásit se',
    checking: 'Ověřuji přihlášení…',
  },
  admin: {
    heading: 'Správa',
    placeholder: 'Zde bude správa dokumentů a okruhů.',
  },
} as const
