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

## 2. Couleur : un fond bleu nuit grisé, l'or, l'ivoire

La plateforme interne n'a qu'un thème, sombre, le même de la connexion aux tableaux de bord. Les valeurs complètes sont dans `wwwroot/css/starbank.css` (§2).

| Nom | Valeur | Rôle |
|---|---|---|
| Fond | `#233244` vers `#1B2737` | un seul fond pour toute la page (`--sb-fond`) |
| Carte | `#26364B` | cartes, fenêtres |
| Carte haute | `#31445D` | pastilles d'icône, avatars |
| Creux | `#131D2A` | rails des onglets et des étapes |
| Nuit | `#07182B` | texte posé sur l'or ou l'ivoire |
| Or | `#E8B44A` (survol `#F2C564`) | action principale, compteurs, icônes des chiffres clés et des tâches |
| Ivoire | `#F6F1E7` | texte principal, élément actif (menu, filtre, étape) |
| Brume | `#CBD4DF` / `#ACB9C8` | textes secondaires |

- **Une seule** action en or par zone visible, toujours en fond plein, avec un texte nuit.
- L'état actif est en ivoire, jamais en or : l'or dit « agir », l'ivoire dit « vous êtes ici ».
- Les teintes d'état (vert, ambre, rouge) ne servent qu'aux statuts, aux alertes et aux résultats.
- **Carte lumière** (`--sb-lumiere`, ivoire vers or, avec les orbites du logo) : le premier chiffre clé d'un écran, et lui seul.
- Le menu et la page de connexion n'ont pas de panneau : une ligne verticale de 2 px (`--sb-separateur`) sépare les deux zones.

### Logo

`wwwroot/img/logo-starbank.svg`, version pour fond sombre, en haut à gauche de la barre latérale (155 × 40) et de la connexion (233 × 60). Toujours sur fond nuit ou carte, jamais déformé, recoloré ni posé sur la carte lumière. `favicon.svg` porte l'étoile seule.

## 3. Espacement : un rythme de 8 px

Valeurs de base : `8 · 16 · 24 · 32 · 48 · 64`.

- Contrôles : champs et menu 44 · filtres et boutons compacts 34 environ · ligne de tableau 52 au minimum.
- Barre latérale : 268 px.
- Écrans de 2400 px et 3200 px de large ou plus (2K et 4K à 100 %) : tout est agrandi de 1,2 et 1,6.

## 4. Échelle typographique

| Niveau | Taille | Graisse |
|---|---|---|
| H1 de page | 30 | Sora 600 |
| Chiffre principal / chiffre clé | 40 / 30 | Sora 600 |
| Titre de carte | 16 | Sora 600 |
| Texte, cellules, menu | 14 | Figtree 500 / 600 |
| Libellés, détails | 12,5 à 13,5 | Figtree 500 / 600 |

Les libellés s'écrivent en casse normale, jamais en capitales.

## 5. Formes et ombres

- Rayons : carte **20** · bloc interne **14** · champ, bouton, élément de menu **12** · filtres, étapes et statuts en pilule.
- Champs, boutons à contour, filtres et cases : contour de **2 px** (`--sb-trait`), fond transparent ; or au focus.
- Cartes : un filet de 1 px léger, aucune ombre. Une seule ombre, `--sb-shadow-float`, pour ce qui flotte (fenêtre, infobulle).

## 6. Inventaire des composants existants

Les artboards cités donnent la structure ; couleurs, rayons et tailles sont ceux des §1 à 5 (refonte du 22/12/2026) et de `starbank.css`.

Source = l'artboard où le motif est défini. On le recopie avec ses classes.

| Composant | Source | Classes / « props » clés |
|---|---|---|
| Bouton principal (fond or + pastille nuit) | `project/Main.dc.html`, `project/Fiche-client.dc.html` | `.bp .tr` · fond or · texte nuit 600 |
| Bouton secondaire (contour) | `project/Fiche-client.dc.html` | `.bo .tr` · contour 1 px blanc à 14 % · transparent |
| Bouton-icône rond | `project/Liste-clients.dc.html` (en-tête) | `.ib .tr` · 48×48 · `aria-label` obligatoire |
| Flèche ↗ en cercle (lien de ligne) | `project/Liste-clients.dc.html` | `.ra .tr` · 42×42 · devient or au survol |
| Champ de saisie | `project/Main.dc.html` | `.fld .tr` · hauteur 44 · rayon 12 · anneau or au focus |
| Champ avec icône / suffixe | `project/Liste-clients.dc.html` (recherche), `project/Ouvrir-compte.dc.html` (montant) | `.fld` ou `.fw` (focus-within) |
| Code à 6 chiffres | `project/Main.dc.html` | grille de 6 `.fld` |
| Interrupteur | `project/Main.dc.html` | `role="switch"`, `aria-checked` |
| Filtres en pilule | `project/Liste-clients.dc.html` | `.fp .tr` · actif = fond ivoire, texte nuit |
| Onglets segmentés | `project/Fiche-client.dc.html` | `role="tablist"` · conteneur noir en pilule · `.tb` |
| Puce de statut | `project/Liste-clients.dc.html` | Actif = ok · Gelé = err · Sans accès = contour |
| Bande de chiffres clés | `project/Liste-clients.dc.html`, `project/Tableau-de-bord.dc.html` | `.sb-kpis` · une carte par chiffre, la première en carte lumière |
| Tableau de données | `project/Liste-clients.dc.html` | `.t` · séparateurs 1 px · survol de ligne |
| Liste d'opérations | `project/Fiche-client.dc.html` | `.op` · icône ronde + libellé + montant |
| Cartes de choix (radio) | `project/Ouvrir-compte.dc.html` | `role="radio"` · `.tc` |
| Indicateur d'étapes | `project/Ouvrir-compte.dc.html` | `<ol>` en pilule, étape courante en ivoire |
| Fenêtre de confirmation | `project/Ouvrir-compte.dc.html` | `role="dialog" aria-modal` · voile `rgba(0,0,0,.66)` |
| Barre latérale + barre supérieure | `project/Tableau-de-bord.dc.html` | `.sb-side`, `.sb-top` · `.np` au survol · un seul élément `aria-current` |

## 7. Nouveaux composants (introduits avec le tableau de bord)

Chacun est défini une fois dans `project/Tableau-de-bord.dc.html`, puis recopié.

| Composant | Pourquoi il est nouveau |
|---|---|
| Barre latérale (`.sb-side`) | Le socle prévoit un menu latéral filtré par rôle. Elle remplace la navigation en pilule. |
| Barre supérieure (`.sb-top`) | Fil d'Ariane, actions globales et utilisateur. |
| Bande de KPI (`.sb-kpis`) | Une carte par chiffre avec son icône ; la première, plus large, porte le chiffre principal. |
| Histogramme interactif | Barres + infobulle au survol. |
| Squelette de chargement (`.sk`) | État de chargement. |
| Bandeau d'erreur | État d'erreur, avec référence d'incident et bouton Réessayer. |
| Bouton danger | Défini dans `project/Action-sensible.dc.html` : uniquement pour une décision irréversible et négative (rejeter, désactiver). |
| Notification flottante | Confirmation d'une action sensible. |

## 8. Interdits

- Une bande de chiffres clés sans hiérarchie : la première carte domine toujours.
- Les héros où tout est centré.
- Les ombres à 0,1 d'opacité posées sur tous les éléments.
- Un deuxième style de bouton principal.
- Les emoji comme icônes (seulement des SVG au trait).
- Une icône hors du jeu `Icones.cs`. Style du jeu : grille 24, trait arrondi d'environ **1,6 px à l'écran** quelle que soit la taille, avec un seul détail en or `.ic-a` (éclat à quatre branches ou point), repris de l'étoile du logo.

## 9. Écarts connus dans les écrans existants

Corrigés le 15/12/2026 : Main, Liste-clients, Fiche-client et Ouvrir-compte utilisent maintenant la barre latérale, les variables `--sb-*`, le rythme de 8 px, des cartes arrondies à 24 px et la police mono pour les identifiants. Plus aucun écran n'aligne trois cartes pastel côte à côte.

Écart restant, assumé : les teintes d'état (sauge, beurre, rouge) en plus de l'or, uniquement pour signaler un statut (§2).

## 10. Variante « espace client » (extraite d'une maquette fintech de référence)

Écran : `project/Espace-client.dc.html`. Le portail client est public et en lecture seule : il a sa propre ambiance, plus douce que le back-office.

- **Fond :** dégradé vertical bleu acier → noir (`#7FA3C9 → #3E5470 → #1A1D22 → #141414`), avec un seul cadre `#0C0C0C` arrondi à 24 px qui contient tout.
- **Cartes :** `#1B1B1B`, rayon 16 (et non 24), pas de bordure, padding 16/16/16/24, espacement 16. Grille en 3 colonnes : 288 · fluide · 384.
- **Accent de la variante :** bleu glacier `#C9DDF2`. Il remplace l'or, qui n'apparaît pas sur cet écran. Il sert à la carte solde (dégradé `#8DB6E6 → #CFE3F7 → #F3F8FD`, texte noir), au dernier segment des barres et aux montants crédités.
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
