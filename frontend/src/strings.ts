/** All user-facing texts. The app is Czech only (F5), so there is no i18n library. */
export const strings = {
  appName: 'Statnice',
  tagline: 'Studijní asistent ke státnicím',
  nav: {
    label: 'Hlavní navigace',
    documents: 'Dokumenty',
    admin: 'Správa',
  },
  documents: {
    heading: 'Dokumenty',
    loading: 'Načítám dokumenty…',
    loadFailed: 'Seznam dokumentů se nepodařilo načíst.',
    empty: 'Zatím nejsou nahrané žádné dokumenty.',
    name: 'Název',
    format: 'Formát',
    statusColumn: 'Stav',
    download: 'Stáhnout',
    downloadLabel: (name: string) => `Stáhnout ${name}`,
    formats: { pdf: 'PDF', word: 'Word' },
    converted: (original: string, stored: string) => `${original} (převedeno do ${stored})`,
    statuses: { processing: 'Zpracovává se', ready: 'Připraveno', failed: 'Chyba zpracování' },
  },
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
    heading: 'Správa dokumentů',
    upload: {
      heading: 'Nahrát dokument',
      file: 'Soubor PDF nebo Word',
      submit: 'Nahrát',
      submitting: 'Nahrávám a zpracovávám…',
      uploaded: (name: string) => `Dokument ${name} byl nahrán.`,
      uploadedButFailed: (name: string) =>
        `Dokument ${name} byl nahrán, ale jeho zpracování selhalo.`,
      missingFile: 'Vyberte soubor k nahrání.',
      unsupportedFileType:
        'Tento typ souboru není podporován. Nahrajte soubor PDF nebo Word (.doc, .docx).',
      invalidPdf: 'Soubor není platné PDF.',
      invalidWord:
        'Soubor není platný dokument Word, nebo je poškozený. Uložte ho ve Wordu znovu a nahrajte ho.',
      conversionFailed:
        'Dokument Word se nepodařilo převést do PDF. Zkuste to prosím znovu později.',
      fileTooLarge: (maxMegabytes: number | null) =>
        maxMegabytes === null
          ? 'Soubor je příliš velký.'
          : `Soubor je příliš velký. Největší povolená velikost je ${maxMegabytes} MB.`,
      failed: 'Nahrání se nezdařilo. Zkuste to prosím znovu.',
    },
    uploadedAt: 'Nahráno',
    details: 'Podrobnosti',
    processedWith: (model: string, length: number | string, overlap: number | string) =>
      `${model}, ${length} tokenů, překryv ${overlap}`,
    failures: {
      noExtractableText:
        'PDF neobsahuje text, který by šlo přečíst (např. sken). Nahrajte PDF s textovou vrstvou.',
      embeddingFailed:
        'Nepodařilo se připravit dokument pro vyhledávání (chyba poskytovatele AI). Nahrajte ho prosím znovu později.',
    },
  },
} as const
