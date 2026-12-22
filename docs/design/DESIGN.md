# DESIGN.md — StarBank · Plateforme interne

Règles appliquées à chaque nouvel écran du canvas. Un écran qui enfreint une règle doit le dire dans sa note de livraison.

## 0. Ce qu'est ce « repo »

Il n'y a ni `package.json`, ni configuration Tailwind, ni `globals.css`, ni shadcn/ui : le projet est un canvas d'artboards `.dc.html` (HTML + styles inline + un `<helmet><style>` par écran).
Les « composants » sont donc des **motifs de balisage** à recopier à l'identique depuis l'artboard source indiqué ci-dessous, avec leurs classes d'état (`.bp`, `.bo`, `.ib`…). On ne réinvente jamais un motif qui existe.

## 1. Polices

Les mêmes que le site public `starbank-web`.

| Rôle | Famille | Usage |
|---|---|---|
| Titres | Sora 600 | H1, titres de carte, chiffres clés |
| Texte | Figtree 500 / 600 | tout le reste ; identifiants et montants en chiffres tabulaires |
| Logo | Unbounded | uniquement dans le logo, vectorisé dans le SVG : la police n'est pas chargée |

Sora et Figtree sont variables, auto-hébergées dans `wwwroot/fonts` (licence OFL) : la CSP n'autorise que `font-src 'self'`. Aucune autre police, aucune graisse sous 500 pour le texte.

## 2. Couleur : gris neutres, un seul accent orange

La plateforme interne n'a qu'un thème, sombre, dans l'esprit de l'éditeur VS Code. Les valeurs complètes sont dans `wwwroot/css/starbank.css` (§2).

| Nom | Valeur | Rôle |
|---|---|---|
| Fond | `#0F0F0F` | fond de page |
| Panneau | `#181818` | menu, recherche |
| Carte | `#1C1C1C` vers `#171717`, de haut en bas | cartes, bande de chiffres clés |
| Relevé | `#222222` / `#2A2A2A` / `#303030` | en-tête de tableau / survol et menu actif / onglet choisi |
| Filet | blanc à 7,5 % | contour des cartes, séparateurs |
| Contour | `#383838` | champs, boutons secondaires |
| Orange | `#FF6A1F` (survol `#FF8443`, texte `#FF7A35`) | action principale, élément actif, données |
| Encre | `#F2F2F2` / `#BDBDBD` / `#939393` | texte principal, secondaire, discret |

- **Une seule** action en orange plein par zone visible, avec un texte `#141414` (6,4:1). Du blanc sur l'orange ne passe pas (2,9:1).
- Élément actif du menu : fond gris, icône et texte orange. Filtre choisi : voile orange à 12 %. Onglet choisi : fond gris.
- Les teintes d'état (vert, ambre, rouge) ne servent qu'aux statuts, aux alertes et aux résultats, en fond très léger.
- Une action négative répétée à chaque ligne d'un tableau garde un contour neutre.

### Logo

`wwwroot/img/logo-starbank.svg` : étoile blanche, anneau et « Bank » orange. En haut à gauche du menu (132 × 34) et de la connexion (466 × 120). Jamais déformé ni posé sur l'orange. `favicon.svg` porte l'étoile seule.

`wwwroot/img/etoile.webp` : l'étoile de la page de connexion, en métal, avec son anneau et sa bille orange. Image de synthèse 3D à fond transparent (1453 × 987), à poser seule sur le fond sombre, sans contour ni ornement autour.

## 3. Espacement : un rythme de 8 px

Valeurs de base : `8 · 16 · 24 · 32 · 48 · 64`. Entre deux cartes : **16**. Dans une carte : **20**.

- Contrôles : champs 40 · boutons, recherche et menu 38 · filtres et boutons compacts 32 · ligne de tableau 52 au minimum.
- Menu : 256 px, en panneau à 12 px du bord de la fenêtre.
- Écrans de 2400 px et 3200 px de large ou plus (2K et 4K à 100 %) : tout est agrandi de 1,2 et 1,6.

## 4. Échelle typographique

| Niveau | Taille | Graisse |
|---|---|---|
| H1 de page | 24 | Sora 600 |
| Chiffre principal / chiffre clé | 32 / 28 | Sora 600 |
| Titre de carte | 15 | Sora 600 |
| Texte, cellules, menu | 14 | Figtree 500 / 600 |
| Libellés, détails | 12 à 13,5 | Figtree 500 / 600 |

Les libellés s'écrivent en casse normale, jamais en capitales. Pas de surtitre qui répète le fil d'Ariane.

## 5. Formes et ombres

- Rayons : menu **16** · carte **14** · bloc interne **10** · champ, bouton, élément de menu **9** · statut **6** · filtres et recherche en pilule.
- **Tout contour et tout séparateur fait 1 px**, champs de connexion compris (`--sb-trait`).
- Aucune ombre sur les cartes. `--sb-shadow-float` pour ce qui flotte (fenêtre, notification).

## 6. Inventaire des composants existants

Les artboards cités donnent la structure ; couleurs, rayons et tailles sont ceux des §1 à 5 (refonte orange du 22/12/2026) et de `starbank.css`.

Source = l'artboard où le motif est défini. On le recopie avec ses classes.

| Composant | Source | Classes / « props » clés |
|---|---|---|
| Bouton principal | `project/Main.dc.html`, `project/Fiche-client.dc.html` | `.bp .tr` · fond orange · texte `#141414` 600 |
| Bouton secondaire (contour) | `project/Fiche-client.dc.html` | `.bo .tr` · contour 1 px · transparent |
| Bouton-icône rond | `project/Liste-clients.dc.html` (en-tête) | `.ib .tr` · 38×38 · `aria-label` obligatoire |
| Chevron en cercle (lien de ligne) | `project/Liste-clients.dc.html` | `.ra .tr` · 30×30 · chevron orange au survol |
| Champ de saisie | `project/Main.dc.html` | `.fld .tr` · hauteur 40 · rayon 9 · contour orange au focus |
| Champ avec icône / suffixe | `project/Liste-clients.dc.html` (recherche), `project/Ouvrir-compte.dc.html` (montant) | `.fld` ou `.fw` (focus-within) |
| Code à 6 chiffres | `project/Main.dc.html` | grille de 6 `.fld` |
| Interrupteur | `project/Main.dc.html` | `role="switch"`, `aria-checked` |
| Filtres en pilule | `project/Liste-clients.dc.html` | `.fp .tr` · actif = voile et contour orange |
| Onglets segmentés | `project/Fiche-client.dc.html` | `role="tablist"` · rail sombre `.seg` · onglet choisi en gris |
| Puce de statut | `project/Liste-clients.dc.html` | Actif = ok · Gelé = err · Sans accès = contour |
| Bande de chiffres clés | `project/Liste-clients.dc.html`, `project/Tableau-de-bord.dc.html` | `.sb-kpis` · une seule carte, filets de 1 px entre les chiffres |
| Tableau de données | `project/Liste-clients.dc.html` | `.t` · en-tête en bande grise · séparateurs 1 px |
| Liste d'opérations | `project/Fiche-client.dc.html` | `.op` · icône ronde + libellé + montant |
| Cartes de choix (radio) | `project/Ouvrir-compte.dc.html` | `role="radio"` · `.tc` |
| Indicateur d'étapes | `project/Ouvrir-compte.dc.html` | `<ol>` en pilule, étape courante en gris, numéro orange |
| Fenêtre de confirmation | `project/Ouvrir-compte.dc.html` | `role="dialog" aria-modal` · voile `rgba(0,0,0,.66)` |
| Barre latérale + barre supérieure | `project/Tableau-de-bord.dc.html` | `.sb-side`, `.sb-top` · `.np` au survol · un seul élément `aria-current` |

## 7. Nouveaux composants (introduits avec le tableau de bord)

Chacun est défini une fois dans `project/Tableau-de-bord.dc.html`, puis recopié.

| Composant | Pourquoi il est nouveau |
|---|---|
| Barre latérale (`.sb-side`) | Le socle prévoit un menu latéral filtré par rôle. Elle remplace la navigation en pilule. |
| Barre supérieure (`.sb-top`) | Fil d'Ariane, actions globales et utilisateur. |
| Menu par métier (`.sb-groupe`) | Avec plusieurs métiers (administrateur), un groupe repliable `<details>` par métier ; avec un seul, une liste simple et ses raccourcis. |
| Bande de KPI (`.sb-kpis`) | Icône cerclée et libellé, chiffre, jauge facultative, puis détail ou tendance en bas. Les chiffres s'alignent d'une cellule à l'autre. |
| Courbe (`.courbe`) | Évolution. Échelle ronde ; curseur, point et infobulle au survol ou au clavier, sans script. |
| Carte de chaleur (`.chaleur`) | Volume par jour et par créneau de 2 h. C'est un vrai tableau. Une seule teinte, du brun à l'orange. |
| Anneau (`.anneau`) | Répartition d'un total en 4 parts au plus, dans l'ordre orange, blanc, gris, ambre ; la légende donne les chiffres. |
| Jauge segmentée (`.jauge`) et repères (`.unites`) | Part d'un total ; un repère par personne quand elles sont 16 au plus. |
| Squelette de chargement (`.sk`) | État de chargement. |
| Bandeau d'erreur | État d'erreur, avec référence d'incident et bouton Réessayer. |
| Bouton danger | Défini dans `project/Action-sensible.dc.html` : uniquement pour une décision irréversible et négative (rejeter, désactiver). |
| Notification flottante | Confirmation d'une action sensible. |

## 8. Interdits

- Les héros où tout est centré.
- Les ombres à 0,1 d'opacité posées sur tous les éléments.
- Un deuxième style de bouton principal.
- Les emoji comme icônes (seulement des SVG au trait).
- Une icône hors du jeu `Icones.cs`. Style du jeu : grille 24, contour seul, trait arrondi de **1,5 px à l'écran** quelle que soit la taille, aucun aplat ni ornement.
- Un contour ou un séparateur de plus de 1 px.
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
