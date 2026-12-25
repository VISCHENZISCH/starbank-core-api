# DESIGN.md — StarBank · Plateforme interne

Règles appliquées à chaque nouvel écran du canvas. Un écran qui enfreint une règle doit le dire dans sa note de livraison.

## 0. Ce qu'est ce « repo »

Il n'y a ni `package.json`, ni configuration Tailwind, ni `globals.css`, ni shadcn/ui : le projet est un canvas d'artboards `.dc.html` (HTML + styles inline + un `<helmet><style>` par écran).
Les « composants » sont donc des **motifs de balisage** à recopier à l'identique depuis l'artboard source indiqué ci-dessous, avec leurs classes d'état (`.bp`, `.bo`, `.ib`…). On ne réinvente jamais un motif qui existe.

## 1. Polices

Les mêmes que le site public `starbank-web`.

| Rôle | Famille | Usage |
|---|---|---|
| Titres et actions | Encode Sans 500 / 600 | H1, titres de carte, chiffres clés, menu, onglets, boutons, en-têtes de tableau |
| Texte | Roboto 400 / 500 / 600 | tout ce qui se lit ; identifiants et montants en chiffres tabulaires |
| Slogan | Michroma 400 | uniquement le slogan sous le logo de la connexion (lettres larges, à la largeur du logo) |
| Logo | Oxanium ExtraBold | uniquement dans le logo, vectorisé dans le SVG : la police n'est pas chargée |

Encode Sans et Roboto sont variables ; avec Michroma, elles sont auto-hébergées dans `wwwroot/fonts` (licence OFL) : la CSP n'autorise que `font-src 'self'`. Aucune autre police, aucune graisse sous 400.

## 2. Couleur : gris neutres, un seul accent orange

La plateforme interne n'a qu'un thème, noir gris, dans l'esprit de l'éditeur VS Code : des surfaces en aplat, sans transparence ni ombre portée ; la seule photo est celle de la page de connexion. Les valeurs complètes sont dans `wwwroot/css/starbank.css` (§2).

| Nom | Valeur | Rôle |
|---|---|---|
| Fond | `#1C1C1C` | page, menu, barre du haut |
| Creux | `#151515` / `#1D1D1D` | rails des onglets / champs |
| Carte | `#262626` | cartes, fenêtres |
| Survol d'une carte | `#2C2C2C` | carte ou chiffre clé sous le pointeur, en fondu de 0,2 s ; pas les cartes à tableau ou à formulaire, où la ligne ou le champ répond seul |
| Relevé | `#313131` / `#3A3A3A` | en-tête de tableau, icônes / survol |
| Plein | blanc `#FFFFFF` vers `#E3E3E3`, texte `#141414` | option choisie : menu, onglet, filtre, étape, carte de choix, page |
| Filet | `#393939` | contour des cartes, séparateurs |
| Contour | `#4E4E4E` / `#545454` | boutons secondaires / champs |
| Orange | `#FF6A1F` (survol `#FF8443`, texte `#FF7A35`) | action principale, élément actif, données |
| Encre | `#FAFAFA` / `#E4E4E4` / `#C6C6C6` | texte principal, secondaire, discret |

- **Une seule** action en orange plein par zone visible, avec un texte `#141414` (6,4:1). Du blanc sur l'orange ne passe pas (2,9:1).
- **Une option choisie est toujours pleine** (blanc, texte sombre), jamais une teinte légère. Les fonds légers sont réservés aux statuts.
- Tout texte garde un contraste d'au moins 4,5:1 sur son fond, carte survolée comprise.
- Fond de page : `#1C1C1C` uni. Aucune image, aucun motif.
- Dans un graphique en barres, les barres sont hachurées en orange et reliées par des pentes ; seule la barre active ou visée est pleine.
- Les teintes d'état (vert, ambre, rouge) ne servent qu'aux statuts, aux alertes et aux résultats, en fond très léger.
- Une action négative répétée à chaque ligne d'un tableau garde un contour neutre.

### Logo

`wwwroot/img/logo-starbank.svg` : étoile blanche, anneau et « Bank » orange. En haut à gauche du menu (toute sa largeur, 255 px environ) et de la connexion (466 × 81). Jamais déformé ni posé sur l'orange. `favicon.svg` porte l'étoile seule.

Étoile régulière à cinq pointes vives, orbite fermée qui passe derrière puis devant elle, texte en Oxanium ExtraBold (OFL) vectorisé. Aplats, aucun effet 3D. Version pour fond clair : `docs/images/logo-starbank-fond-clair.svg`.

`wwwroot/img/connexion.webp` : la photo de la page de connexion (immeuble de verre), en noir et gris, sans bleu. À gauche, bord à bord, sous un voile `#131313` ; elle porte le logo, le slogan, l'accroche et trois atouts, sans filet entre eux (icônes de 64 px en blanc et orange, `atout-…`, réservées à cette page). Une lame orange en biais la sépare du formulaire : 12 px en haut, 3 px en bas, sans filet ni bordure. Le bas de la photo se fond dans le voile sombre, sans décor. Toute la partie droite, de la lame au bord de l'écran, n'a qu'un seul fond : `#262626`, celui du formulaire, sans plaque ni contour fermé. Décor : un seul motif d'angle (`_CadreConnexion`), tige grise de 2 px terminée par un point orange, barre orange à 45°, repères gris ; en haut à gauche, puis le même retourné en bas à droite. En haut à droite, une ligne grise vient du bord de l'écran, descend à 45° et s'efface, au-dessus de quatre barres penchées, trois grises et une orange. Le même motif, retourné, est en bas à gauche, aligné sur le coin haut gauche, sans toucher la lame. Entre les deux motifs du bas, centré sous le formulaire : l'engrenage `atout-engrenage` et « Une banque plus proche de vous » (`_SignatureConnexion`), sans filet. Rien d'autre autour du formulaire, qui ne touche jamais le décor. Partie gauche commune aux deux pages : `Pages/Shared/_AccueilConnexion.cshtml`. Photo et décor masqués sur mobile.

## 3. Espacement : un rythme de 8 px

Valeurs de base : `8 · 16 · 24 · 32 · 48 · 64`. Entre deux cartes, et entre le bord d'une carte et son contenu : **24**. Dans une carte : **20**.

- Contrôles : champs 54 · boutons, recherche et menu 44 · filtres 40 · boutons compacts 38 · ligne de tableau 62 au minimum.
- Formulaires : titre à gauche (180 px au plus), champs à droite sur 560 px au plus, deux par ligne. Un champ n'occupe jamais toute la page.
- Menu : 296 px, sur toute la hauteur, collé au bord. Sa tête et la barre du haut font 76 px : leurs filets se rejoignent.
- Écrans de 2400 px et 3200 px de large ou plus (2K et 4K à 100 %) : tout est agrandi de 1,2 et 1,6.

## 4. Échelle typographique

| Niveau | Taille | Graisse |
|---|---|---|
| `--sb-t7` chiffre clé | 34 | Encode Sans 600 |
| `--sb-t6` titre de page | 28 | Encode Sans 600 |
| `--sb-t5` chiffre moyen | 22 | Encode Sans 600 |
| `--sb-t4` titre de carte | 19 | Encode Sans 600 |
| `--sb-t3` texte, cellules, menu, champs, boutons | 16 | Roboto 400 à 600, Encode Sans pour ce qui se clique |
| `--sb-t2` détail, aide | 15 | Roboto 400 à 600, Encode Sans pour ce qui se clique |
| `--sb-t1` repère, statut, en-tête de tableau | 14 | Roboto 400 à 600, Encode Sans pour ce qui se clique |

Aucune autre taille, sauf le grand chiffre et l'accroche de la connexion. Rien sous 14 px.

Les libellés s'écrivent en casse normale, jamais en capitales. Seule exception : le slogan de la page de connexion. Pas de surtitre qui répète le fil d'Ariane.

## 5. Formes et ombres

- **Fenêtre étroite (≤ 760 px) :** « Aide » et « Verrouiller le poste » restent toujours visibles sous le menu ; le menu défile jusqu'à la page en cours.
- **Client dans un tableau :** toujours son image (`<sb-avatar nom=…>`) devant son nom.
- **Un seul rayon, 4 px (`--sb-r`) :** cartes, boutons, champs, filtres, onglets, statuts, fenêtres, et barre de recherche. Exception : les champs de la connexion sont à 12 px. Un rond seulement pour l'image d'une personne (cercle complet), un point ou un bouton radio. Seuls les petits repères des graphiques (jauges, cases de chaleur) sont à 2 ou 3 px.
- **Filet des cartes et des panneaux :** 1 px, une seule teinte opaque (`--sb-line`, `#393939`), jamais de transparence, pour que les angles restent nets.
- **Tout contour et tout séparateur fait 1 px** (`--sb-trait`), sauf les champs de connexion : 2 px, sur 66 px de haut.
- **Boutons :** aplat orange pour l'action principale ; aplat gris sans contour pour les autres, un ton au-dessus de leur support. Au survol seulement : arête claire de 1 px en haut et lumière intérieure douce (`--sb-relief`). Aucune ombre portée ni dégradé.
- **Fin de session (`.session`, bas du menu) :** anneau orange de 68 px qui se vide autour d'un chrono (`chrono`, 46 px : tirets, flèche et deux aiguilles fines), temps restant en 28 px, et poste : un ordinateur portable (`ecran`, trait fin, 22 px) puis « #1 » en gras à la même taille, sous le mot « dans ». La machine elle-même s'écrit « #1 », jamais « ::1 » ; un nom de poste long passe sur sa propre ligne, en 14 px. Tenu à jour sans recharger. Dans la dernière demi-heure, tout passe au rouge clair et le texte dit « Session bientôt fermée ».
- **Notifications :** la cloche au trait, 28 px, sans plaque (`.ib--nu`) ; un point rouge (`#F5203A`), détaché en haut à droite, quand il y a quelque chose à traiter.
- **Menu et barre du haut :** même fond que la page, séparés d'elle par un filet, sans arrondi.
- **Chiffres clés :** pas de carte, des colonnes posées sur la page entre deux filets et séparées par un filet de 1 px.
- **Mouvements :** une seule durée, `--sb-duree` (0,5 s, départ vif et arrivée douce), pour les survols, les changements d'état et le fondu d'une page à l'autre ; l'entrée active du menu glisse. Les graphiques et les jauges se dessinent une fois, à l'arrivée (1,2 seconde au plus). Au survol, seules les couleurs changent, jamais d'ombre portée. Rien ne bouge si le poste demande de réduire les animations.
- Aucune ombre portée dans la page. `--sb-shadow-float` pour ce qui flotte (fenêtre, notification).

## 6. Inventaire des composants existants

Les artboards cités donnent la structure ; couleurs, rayons et tailles sont ceux des §1 à 5 (refonte orange du 22/12/2026) et de `starbank.css`.

Source = l'artboard où le motif est défini. On le recopie avec ses classes.

| Composant | Source | Classes / « props » clés |
|---|---|---|
| Bouton principal | `project/Main.dc.html`, `project/Fiche-client.dc.html` | `.bp .tr` · fond orange · texte `#141414` 600 |
| Bouton secondaire (contour) | `project/Fiche-client.dc.html` | `.bo .tr` · aplat gris, arête claire au survol |
| Bouton-icône | `project/Liste-clients.dc.html` (en-tête) | `.ib .tr` · 44×44 · `aria-label` obligatoire |
| Chevron (lien de ligne) | `project/Liste-clients.dc.html` | `.ra .tr` · 36×36 |
| Champ de saisie | `project/Main.dc.html` | `.fld .tr` · hauteur 54 · rayon 4 · contour orange au focus |
| Champ avec icône / suffixe | `project/Liste-clients.dc.html` (recherche), `project/Ouvrir-compte.dc.html` (montant) | `.fld` ou `.fw` (focus-within) |
| Code à 6 chiffres | `project/Main.dc.html` | grille de 6 `.fld` |
| Interrupteur | `project/Main.dc.html` | `role="switch"`, `aria-checked` |
| Filtres | `project/Liste-clients.dc.html` | `.fp .tr` · choisi = plein |
| Onglets segmentés | `project/Fiche-client.dc.html` | `role="tablist"` · rail sombre `.seg` · onglet choisi plein |
| Puce de statut | `project/Liste-clients.dc.html` | Actif = ok · Gelé = err · Sans accès = contour |
| Bande de chiffres clés | `project/Liste-clients.dc.html`, `project/Tableau-de-bord.dc.html` | `.sb-kpis` · sans carte, filets de 1 px en haut, en bas et entre les chiffres |
| Tableau de données | `project/Liste-clients.dc.html` | `.t` · en-tête en bande grise · séparateurs 1 px |
| Liste d'opérations | `project/Fiche-client.dc.html` | `.op` · icône ronde + libellé + montant |
| Cartes de choix (radio) | `project/Ouvrir-compte.dc.html` | `role="radio"` · `.tc` · **toujours carrées**, sur toutes les pages et dans les fenêtres : 184 px de côté au moins, 240 au plus ; la choisie est pleine. Les dessins de « Mes paramètres » (`.dessin`) sont carrés aussi |
| Indicateur d'étapes | `project/Ouvrir-compte.dc.html` | `<ol>`, étape courante pleine, numéro orange |
| Fenêtre de confirmation | `project/Ouvrir-compte.dc.html` | `role="dialog" aria-modal` · voile `rgba(0,0,0,.66)` · curseur sur le champ en erreur, sinon le premier champ, sinon les boutons, jamais sur la croix · boutons à droite · succès : coche et croix sur la même ligne, titre dessous |
| Barre latérale + barre supérieure | `project/Tableau-de-bord.dc.html` | `.sb-side`, `.sb-top` · `.np` au survol · un seul élément `aria-current` |

## 7. Nouveaux composants (introduits avec le tableau de bord)

Chacun est défini une fois dans `project/Tableau-de-bord.dc.html`, puis recopié.

| Composant | Pourquoi il est nouveau |
|---|---|
| Barre latérale (`.sb-side`) | Le socle prévoit un menu latéral filtré par rôle. Elle remplace la navigation horizontale du prototype. |
| Barre supérieure (`.sb-top`) | Fil d'Ariane, recherche, notifications, image de l'employé avec « Administrateur » ou « Employé » à côté, jamais son nom (lien vers « Mes paramètres »), et action principale. |
| Image d'une personne (`<sb-avatar>`, `.avatar`) | Ronde, 40, 48, 64 ou 112 px, jamais d'initiales. Client : un des 20 dessins de `wwwroot/img/avatars/`, tiré de son nom, toujours le même. Employé : sa photo ou le dessin qu'il a choisi ; sinon l'image de son statut, personne devant son poste (`employe.svg`, portable orange) ou personne en costume pour un administrateur (`administrateur.svg`, fond orange). Dessins en couleurs de terre, vert et orange, sans bleu. |
| Menu par métier (`.sb-groupe`) | Avec plusieurs métiers (administrateur), un groupe repliable `<details>` par métier ; avec un seul, une liste simple et ses raccourcis. |
| Bande de KPI (`.sb-kpis`) | Icône et libellé, chiffre, jauge facultative, puis détail ou tendance en bas. Les chiffres s'alignent d'une cellule à l'autre. |
| Barre de recherche (`<sb-recherche>`, `.rech`) | Partout la même : champ gris de 46 px, un cran plus clair que son support (page `#303030`, carte `#393939`), et bouton blanc au bout, qui envoie la recherche. Le bouton passe à l'orange pendant la saisie. |
| Graphique en colonnes (`_Histogramme`, `.hg`) | Deux dessins. **Barres** hachurées, reliées par des pentes, libellé et valeur en tête de colonne, pour comparer des quantités : l'échelle part toujours de zéro. **Courbe** lissée (`courbe: true`) pour une grandeur suivie dans le temps ; elle passe par chaque valeur sans la dépasser. Libellé et valeur sous le point. Repères horizontaux, bulle au survol ou au clavier, sans script. Si l'échelle d'une courbe ne part pas de zéro, la page l'écrit. Trois colonnes au moins. |
| Écran de lecture (`.carte-lecture`, `.faq`) | Aide et Notifications : une carte de 820 px au plus ; une question par ligne, réponse dépliée au clic. |
| Écran sans contenu (`.etat-carte`) | Erreur, page introuvable, accès refusé : une carte de 560 px au plus, un titre, une explication, une seule action. Sans menu (`.etat-page`), elle est centrée et porte le logo. |
| Carte de chaleur (`.chaleur`) | Volume par jour et par créneau de 2 h. C'est un vrai tableau. Une seule teinte, du brun à l'orange. |
| Anneau (`.anneau`) | Répartition d'un total en 4 parts au plus, dans l'ordre orange, blanc, gris, ambre ; la légende donne les chiffres. |
| Jauge (`.jauge`) et repères (`.unites`) | Part d'un total ; un repère par personne quand elles sont 16 au plus. |
| Squelette de chargement (`.sk`) | État de chargement. |
| Bandeau d'erreur | État d'erreur, avec référence d'incident et bouton Réessayer. |
| Bouton danger | Défini dans `project/Action-sensible.dc.html` : uniquement pour une décision irréversible et négative (rejeter, désactiver). |
| Notification flottante | Confirmation d'une action sensible. |

## 8. Interdits

- Les héros où tout est centré.
- Les ombres à 0,1 d'opacité posées sur tous les éléments.
- Un deuxième style de bouton principal.
- Les emoji comme icônes (seulement des SVG au trait).
- Une icône hors du jeu `Icones.cs`. Style du jeu, en deux tons : grille 24, contour arrondi de **1,6 px à l'écran** quelle que soit la taille, forme principale teintée à 20 % de la même couleur. Quelques icônes sont pleines, d'une seule couleur, avec les détails évidés : `horloge` (en attente, historique), `valide`, `cle`, `graphique`, `cadenas`, `calendrier`, `courriel`, `employe` (silhouette de l'avatar des employés). **Validé ou réussi :** `valide` (badge) pour un objet ou un nombre validé, `succes` (cercle ouvert) pour une action réussie : fenêtre, notification, étape faite. `rejete` pour un objet rejeté ; `coche` seulement dans une case à cocher, `fermer` seulement pour fermer. Un même sens garde la même icône partout. Tailles : chiffres clés 24, menu 22, listes 20, boutons 18.
- Une image de fond, un effet de verre.
- Un contour ou un séparateur de plus de 1 px.
- Un fond léger pour montrer une option choisie.
- Un graphique sur des chiffres inventés, ou tronqué sans le dire.

## 9. Écarts connus dans les écrans existants

Corrigés le 15/12/2026 : Main, Liste-clients, Fiche-client et Ouvrir-compte utilisent maintenant la barre latérale, les variables `--sb-*`, le rythme de 8 px, des cartes arrondies à 24 px et la police mono pour les identifiants. Plus aucun écran n'aligne trois cartes pastel côte à côte.

Écart restant, assumé : les teintes d'état (sauge, beurre, rouge) en plus de l'orange, uniquement pour signaler un statut (§2).

## 10. Variante « espace client » (extraite d'une maquette fintech de référence)

Écran : `project/Espace-client.dc.html`. Le portail client est public et en lecture seule : il a sa propre ambiance, plus douce que le back-office.

- **Fond :** dégradé vertical bleu acier → noir (`#7FA3C9 → #3E5470 → #1A1D22 → #141414`), avec un seul cadre `#0C0C0C` arrondi à 24 px qui contient tout.
- **Cartes :** `#1B1B1B`, rayon 16 (et non 24), pas de bordure, padding 16/16/16/24, espacement 16. Grille en 3 colonnes : 288 · fluide · 384.
- **Accent de la variante :** bleu glacier `#C9DDF2`. Il remplace l'orange, qui n'apparaît pas sur cet écran. Il sert à la carte solde (dégradé `#8DB6E6 → #CFE3F7 → #F3F8FD`, texte noir), au dernier segment des barres et aux montants crédités.
- **Couleurs de la jauge :** cyan `#3FC1C9`, glacier `#DDE9F5`, rose `#E08AD6`, gris `#6F6F6F`. Elles ne servent qu'aux catégories de dépenses.
- **Chiffres :** montants en 400 (et non 200), avec l'unité « F » plus petite et grisée, comme les centimes de la référence. Solde 72 px, cartes 32 px, carte bancaire 40 px.
- **Boutons ronds :** flèche en 32 px avec un trait de 1 px à 12 % en haut à droite de chaque carte.
- **Barres empilées :** 4 segments séparés de 3 px, rayon 6, du plus sombre (en bas) au glacier (en haut). Le mois survolé passe à l'opacité 1, les autres sont à 0,5.
- **Interactions :** œil pour masquer tous les montants, légende de la jauge cliquable (bande grise épaisse sur le segment choisi), survol des mois du budget, onglets Tout · Entrées · Sorties.
- **Différences voulues avec la référence :** aucune marque ni aucun logo tiers, pas de photos de personnes (initiales à la place). Le bloc « transfert rapide » devient « Mon conseiller », parce que le portail n'émet aucune opération.

## 11. Section 8 · thème lavande (portail client, version claire)

La fiche complète est sur le plan de travail `project/Style-lavande.dc.html` et l'écran sur `project/Espace-client-lavande.dc.html`. En résumé :

- **Polices :** Outfit (400/500/600) et JetBrains Mono pour les numéros.
- **Couleurs :** encre `#141218`, lavande vive `#8C6CF2`, voile `#F4F1FD`, panneau `#F8F6FD`.
- **Rayons :** 20 pour les cartes, 16 pour les barres et les cartes bancaires, 12 pour les boutons.
- **Ombres :** toujours teintées de lavande.
- **Écart assumé :** cette variante enfreint la règle « pas de dégradé violet sur blanc » du §8. Elle reste réservée au portail client et n'apparaît jamais dans le back-office.

## 12. Section 9 · thème lime et violet (pilotage d'agence)

La fiche complète est sur le plan de travail `project/Style-lime.dc.html` et l'écran sur `project/Pilotage-agence.dc.html`. En résumé :

- **Police :** Urbanist (chiffres en 400, titres en 600).
- **Couleurs :** lime `#D7F26B` pour l'état actif, violet `#9C88F5` réservé au graphique, trois niveaux de gris (`#333` → `#161616` → `#212121`).
- **Motifs :** hachures à 135° pour les niveaux faibles, aplats pour les niveaux forts.
- **Écart assumé :** deux accents au lieu d'un (§2). Cette exception est propre à ce thème.
