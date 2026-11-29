/** All user-facing texts. The app is Czech only (F5), so there is no i18n library. */
export const strings = {
  appName: 'Statnice',
  tagline: 'Studijní asistent ke státnicím',
  nav: {
    label: 'Hlavní navigace',
    chat: 'Chat',
    documents: 'Dokumenty',
    admin: 'Správa',
    adminTopics: 'Témata',
  },
  documents: {
    heading: 'Dokumenty',
    loading: 'Načítám dokumenty…',
    loadFailed: 'Seznam dokumentů se nepodařilo načíst.',
    empty: 'Zatím nejsou nahrané žádné dokumenty.',
    emptyForTopic: 'K tomuto tématu zatím nejsou žádné dokumenty.',
    topics: 'Témata',
    noTopics: 'Bez tématu',
    name: 'Název',
    format: 'Formát',
    statusColumn: 'Stav',
    download: 'Stáhnout',
    downloadLabel: (name: string) => `Stáhnout ${name}`,
    formats: { pdf: 'PDF', word: 'Word', html: 'HTML' },
    converted: (original: string, stored: string) => `${original} (převedeno do ${stored})`,
    statuses: { processing: 'Zpracovává se', ready: 'Připraveno', failed: 'Chyba zpracování' },
  },
  chat: {
    heading: 'Zeptejte se na státnice',
    intro:
      'Asistent odpovídá jen z nahraných studijních materiálů a u odpovědi uvádí, odkud čerpá. Ptejte se česky nebo anglicky.',
    question: 'Vaše otázka',
    placeholder: 'Např. Jaký je rozdíl mezi maticí a determinantem?',
    ask: 'Zeptat se',
    you: 'Vy',
    answer: 'Odpověď',
    typing: 'Asistent píše odpověď…',
    /** A citation names the page of a PDF, or the section of an HTML document. */
    citation: (documentName: string, page: number | null, section: string | null) =>
      page !== null
        ? `${documentName}, s. ${page}`
        : section !== null
          ? `${documentName}, oddíl ${section}`
          : documentName,
    errors: {
      providerError:
        'Asistent teď nemůže odpovědět, protože selhal poskytovatel AI. Zkuste to prosím za chvíli znovu.',
      emptyQuestion: 'Napište prosím otázku.',
      questionTooLong: (maxLength: number) =>
        `Otázka je příliš dlouhá. Zkraťte ji prosím na nejvýše ${maxLength} znaků.`,
      unknownTopic: 'Zvolené téma už neexistuje. Vyberte prosím jiné.',
      failed: 'Odpověď se nepodařilo načíst. Zkuste to prosím znovu.',
    },
  },
  /** The in-app PDF viewer: a document from the list, or a cited passage (F3, F4). */
  viewer: {
    loading: 'Načítám dokument…',
    notFound: 'Tento dokument neexistuje.',
    loadFailed: 'Dokument se nepodařilo načíst. Zkuste to prosím znovu.',
    fileFailed: 'Dokument se nepodařilo zobrazit. Můžete si ho stáhnout.',
    page: (pageNumber: number) => `Strana ${pageNumber}`,
    pages: 'Stránky dokumentu',
    zoomIn: 'Přiblížit',
    zoomOut: 'Oddálit',
    zoom: 'Přiblížení',
    zoomLevel: (percent: number) => `${percent} %`,
    citedPassage: 'Citovaná pasáž',
    close: 'Zavřít',
    openCitation: (label: string) => `Otevřít ${label}`,
    backToDocuments: 'Zpět na dokumenty',
  },
  /** Choosing one exam topic, or all of them: the chat and the document list. */
  topicSelect: {
    label: 'Téma',
    all: 'Všechna témata',
  },
  topics: {
    heading: 'Témata státnic',
    intro:
      'Témata slouží k třídění dokumentů. Dokument může patřit k více tématům, nebo k žádnému.',
    loading: 'Načítám témata…',
    loadFailed: 'Témata se nepodařilo načíst.',
    empty: 'Zatím nejsou vytvořená žádná témata.',
    listLabel: 'Témata',
    cancel: 'Zrušit',
    create: {
      heading: 'Nové téma',
      name: 'Název nového tématu',
      submit: 'Přidat',
      submitting: 'Přidávám…',
    },
    rename: {
      button: 'Přejmenovat',
      label: (name: string) => `Přejmenovat ${name}`,
      newName: (name: string) => `Nový název tématu ${name}`,
      save: 'Uložit',
    },
    delete: {
      button: 'Smazat',
      label: (name: string) => `Smazat ${name}`,
      confirmation: (name: string) =>
        `Opravdu smazat téma ${name}? Dokumenty zůstanou, jen už nebudou patřit k tomuto tématu.`,
      confirm: 'Ano, smazat',
      failed: 'Téma se nepodařilo smazat. Zkuste to prosím znovu.',
    },
    errors: {
      emptyName: 'Napište název tématu.',
      duplicateName: 'Téma s tímto názvem už existuje. Zvolte jiný název.',
      nameTooLong: (maxLength: number | null) =>
        maxLength === null
          ? 'Název je příliš dlouhý.'
          : `Název je příliš dlouhý. Může mít nejvýše ${maxLength} znaků.`,
      notFound: 'Toto téma už neexistuje. Obnovte prosím stránku.',
      failed: 'Téma se nepodařilo uložit. Zkuste to prosím znovu.',
    },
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
      file: 'Soubor PDF, HTML nebo Word',
      submit: 'Nahrát',
      submitting: 'Nahrávám a zpracovávám…',
      uploaded: (name: string) => `Dokument ${name} byl nahrán.`,
      uploadedButFailed: (name: string) =>
        `Dokument ${name} byl nahrán, ale jeho zpracování selhalo.`,
      missingFile: 'Vyberte soubor k nahrání.',
      unsupportedFileType:
        'Tento typ souboru není podporován. Nahrajte soubor PDF, HTML (.html, .htm) nebo Word (.doc, .docx).',
      invalidPdf: 'Soubor není platné PDF.',
      invalidHtml:
        'Soubor není platná webová stránka HTML. Uložte ji z prohlížeče jako HTML a nahrajte ji znovu.',
      invalidWord:
        'Soubor není platný dokument Word, nebo je poškozený. Uložte ho ve Wordu znovu a nahrajte ho.',
      conversionFailed:
        'Dokument Word se nepodařilo převést do PDF. Zkuste to prosím znovu později.',
      fileTooLarge: (maxMegabytes: number | null) =>
        maxMegabytes === null
          ? 'Soubor je příliš velký.'
          : `Soubor je příliš velký. Největší povolená velikost je ${maxMegabytes} MB.`,
      failed: 'Nahrání se nezdařilo. Zkuste to prosím znovu.',
      topics: 'Témata dokumentu',
      noTopics: 'Zatím nejsou vytvořená žádná témata.',
      createTopics: 'Vytvořte je na stránce Témata.',
      unknownTopic: 'Některé z vybraných témat mezitím někdo smazal. Vyberte témata znovu.',
    },
    documentTopics: {
      edit: 'Upravit témata',
      editLabel: (name: string) => `Upravit témata dokumentu ${name}`,
      legend: (name: string) => `Témata dokumentu ${name}`,
      save: 'Uložit témata',
      cancel: 'Zrušit',
      failed: 'Témata se nepodařilo uložit. Zkuste to prosím znovu.',
      rejected: {
        unknownTopic: 'Některé z vybraných témat mezitím někdo smazal. Vyberte témata znovu.',
        notFound: 'Dokument už neexistuje. Obnovte prosím stránku.',
      },
    },
    uploadedAt: 'Nahráno',
    details: 'Podrobnosti',
    processedWith: (model: string, length: number | string, overlap: number | string) =>
      `${model}, ${length} tokenů, překryv ${overlap}`,
    failures: {
      noExtractableText:
        'PDF neobsahuje text, který by šlo přečíst (např. sken). Nahrajte PDF s textovou vrstvou.',
      noExtractableTextHtml: 'Stránka HTML neobsahuje žádný text. Nahrajte stránku s textem.',
      embeddingFailed:
        'Nepodařilo se připravit dokument pro vyhledávání (chyba poskytovatele AI). Nahrajte ho prosím znovu později.',
    },
  },
} as const
