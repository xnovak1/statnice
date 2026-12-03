/** All user-facing texts. The app is Czech only (F5), so there is no i18n library. */
export const strings = {
  appName: 'Statnice',
  tagline: 'Studijní asistent ke státnicím',
  nav: {
    label: 'Hlavní navigace',
    chat: 'Chat',
    quiz: 'Kvíz',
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
    history: 'Historie konverzací',
    historyEmpty: 'Zatím žádné konverzace.',
    newConversation: 'Nová konverzace',
    clearHistory: 'Vymazat historii',
    historyNote: 'Konverzace se ukládají jen v tomto prohlížeči.',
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
      invalidHistory: 'Konverzace je příliš dlouhá. Začněte prosím novou konverzaci.',
      /** The CAPTCHA solution was refused twice (L2); a reload starts over with a new challenge. */
      captchaFailed: 'Nepodařilo se ověřit, že otázku posílá člověk. Načtěte prosím stránku znovu.',
      /** `askAgain` is when the visitor may ask again (from `askAgainAt`), or `null` when it is not known. */
      rateLimited: (askAgain: string | null) =>
        askAgain === null
          ? 'Dosáhli jste limitu otázek. Zkuste to prosím později.'
          : `Dosáhli jste limitu otázek. Další otázku můžete položit ${askAgain}.`,
      /** The daily cap on AI cost is reached (F9); it resets at midnight Europe/Prague. */
      dailyCapReached:
        'Dnešní limit nákladů na AI je vyčerpaný. Asistent bude znovu k dispozici zítra (po půlnoci).',
      failed: 'Odpověď se nepodařilo načíst. Zkuste to prosím znovu.',
    },
    /** When a limit lets the visitor ask again: the time, with the date when it is not today. */
    askAgainAt: (time: string, date: string | null) =>
      date === null ? `v ${time}` : `${date} v ${time}`,
  },
  /** Quiz mode (L1): a question from the documents, the visitor's answer and its evaluation. */
  quiz: {
    heading: 'Kvíz',
    intro:
      'Asistent vám položí otázku z nahraných studijních materiálů a ohodnotí vaši odpověď. U hodnocení uvede, kde si chybějící látku přečíst. Odpovídat můžete česky nebo anglicky.',
    start: 'Začít kvíz',
    generating: 'Připravuji otázku…',
    question: 'Otázka',
    answer: 'Vaše odpověď',
    placeholder: 'Odpovězte vlastními slovy, jako u zkoušky.',
    submit: 'Odeslat odpověď',
    evaluating: 'Hodnotím odpověď…',
    evaluation: 'Hodnocení',
    yourAnswer: 'Vaše odpověď',
    skip: 'Přeskočit',
    next: 'Další otázka',
    retry: 'Zkusit znovu',
    newQuestion: 'Nová otázka',
    /** How many of the evaluated answers were correct in this quiz. */
    score: (correct: number, answered: number) => `Správně: ${correct} / ${answered}`,
    verdicts: { correct: 'Správně', partial: 'Částečně správně', incorrect: 'Špatně' },
    errors: {
      emptyAnswer: 'Napište prosím odpověď.',
      answerTooLong: (maxLength: number) =>
        `Odpověď je příliš dlouhá. Zkraťte ji prosím na nejvýše ${maxLength} znaků.`,
      invalidQuiz: 'Otázku se nepodařilo ohodnotit. Vyžádejte si prosím novou otázku.',
      /** The CAPTCHA solution was refused twice (L2); a reload starts over with a new challenge. */
      captchaFailed: 'Nepodařilo se ověřit, že kvíz používá člověk. Načtěte prosím stránku znovu.',
      noPassages: 'Zatím nejsou připravené žádné dokumenty, ze kterých by šlo položit otázku.',
      noPassagesInTopic:
        'K tomuto tématu zatím nejsou připravené žádné dokumenty, ze kterých by šlo položit otázku. Vyberte prosím jiné téma.',
      sourcesGone:
        'Dokument, ze kterého otázka vznikla, mezitím někdo smazal. Vyžádejte si prosím novou otázku.',
      failed: 'Kvíz se nepodařilo načíst. Zkuste to prosím znovu.',
    },
  },
  /** The in-app PDF viewer: a document from the list, or a cited passage (F3, F4). */
  viewer: {
    loading: 'Načítám dokument…',
    /** The document is gone (the admin deleted it), e.g. an old citation or link from the history. */
    deleted: 'Tento dokument byl smazán, a proto ho už nelze zobrazit.',
    /** The document was uploaded but is still being processed in the background (L3), so it has no file to show yet. */
    processing: 'Tento dokument se ještě zpracovává, a proto ho zatím nelze zobrazit.',
    /** Processing the document failed, so it has no file to show. */
    failed: 'Tento dokument se nepodařilo zpracovat, a proto ho nelze zobrazit.',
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
  /** Choosing any number of exam topics for a document: the upload form and the topic editor. */
  topicMultiSelect: {
    none: 'Bez témat',
    count: (n: number) => (n === 1 ? '1 téma' : n >= 2 && n <= 4 ? `${n} témata` : `${n} témat`),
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
      heading: 'Nahrát dokumenty',
      file: 'Soubory PDF, HTML nebo Word',
      submit: 'Nahrát',
      submitting: 'Nahrávám…',
      uploaded: (name: string) =>
        `Dokument ${name} byl nahrán a zpracovává se. Můžete nahrát další.`,
      uploadedMany: (count: number) =>
        `Nahrané dokumenty (${count}) se zpracovávají. Můžete nahrát další.`,
      failedFile: (file: string, reason: string) => `${file}: ${reason}`,
      missingFile: 'Vyberte soubor k nahrání.',
      unsupportedFileType:
        'Tento typ souboru není podporován. Nahrajte soubor PDF, HTML (.html, .htm) nebo Word (.doc, .docx).',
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
    deleteDocument: {
      button: 'Smazat',
      label: (name: string) => `Smazat dokument ${name}`,
      title: 'Smazat dokument?',
      description: (name: string) =>
        `Dokument ${name} bude smazán i se všemi pasážemi. Asistent ho už nebude používat ani citovat. Tuto akci nelze vrátit.`,
      confirm: 'Ano, smazat',
      deleting: 'Mažu…',
      cancel: 'Zrušit',
      deleted: (name: string) => `Dokument ${name} byl smazán.`,
      failed: 'Dokument se nepodařilo smazat. Zkuste to prosím znovu.',
    },
    actions: 'Akce',
    uploadedAt: 'Nahráno',
    details: 'Podrobnosti',
    processedWith: (model: string, length: number | string, overlap: number | string) =>
      `${model}, ${length} tokenů, překryv ${overlap}`,
    failures: {
      noExtractableText:
        'PDF neobsahuje text, který by šlo přečíst (např. sken). Nahrajte PDF s textovou vrstvou.',
      noExtractableTextHtml: 'Stránka HTML neobsahuje žádný text. Nahrajte stránku s textem.',
      embeddingFailed:
        'Dokument se nepodařilo připravit pro vyhledávání ani po několika pokusech (chyba poskytovatele AI). Smažte ho a nahrajte ho prosím znovu později.',
      fileUnavailable:
        'Uložený soubor se nepodařilo přečíst, a tak ho nešlo přeindexovat. Smažte dokument a nahrajte ho znovu.',
      invalidPdf: 'Soubor není platné PDF. Nahrajte ho znovu jako platné PDF.',
      invalidHtml:
        'Soubor není platná webová stránka HTML. Uložte ji z prohlížeče jako HTML a nahrajte ji znovu.',
      invalidWord:
        'Soubor není platný dokument Word, nebo je poškozený. Uložte ho ve Wordu znovu a nahrajte ho.',
      conversionFailed:
        'Dokument Word se nepodařilo převést do PDF ani po několika pokusech. Smažte ho a nahrajte ho prosím znovu později.',
      processingFailed:
        'Zpracování dokumentu se nepodařilo ani po několika pokusech. Smažte ho a nahrajte ho prosím znovu.',
    },
    outdated: 'Zastaralé',
    outdatedTitle: 'Zpracováno s jiným nastavením, než je nyní. Dokument je potřeba přeindexovat.',
    reindex: {
      heading: 'Zastaralé dokumenty',
      description: (count: number) =>
        `${
          count === 1
            ? '1 dokument byl zpracován'
            : count >= 2 && count <= 4
              ? `${count} dokumenty byly zpracovány`
              : `${count} dokumentů bylo zpracováno`
        } s jiným nastavením (model embeddingů, délka nebo překryv pasáží), než je nyní. Přeindexováním se jejich pasáže vytvoří znovu podle současného nastavení, bez nového nahrávání.`,
      button: 'Přeindexovat',
      running: 'Přeindexovávám…',
      queued: (count: number) =>
        count === 0
          ? 'Žádný dokument už není potřeba přeindexovat.'
          : `K přeindexování ${
              count === 1
                ? 'zařazen 1 dokument. Zpracuje'
                : count >= 2 && count <= 4
                  ? `zařazeny ${count} dokumenty. Zpracují`
                  : `zařazeno ${count} dokumentů. Zpracuje`
            } se na pozadí, seznam se sám obnovuje.`,
      failed: 'Přeindexování se nezdařilo. Zkuste to prosím znovu.',
    },
  },
} as const
