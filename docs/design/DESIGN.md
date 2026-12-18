# DESIGN.md — StarBank · Plateforme interne

Règles appliquées à chaque nouvel écran du canvas. Un écran qui enfreint une règle doit le dire dans sa note de livraison.

## 0. Ce qu'est ce « repo »

Il n'y a ni `package.json`, ni configuration Tailwind, ni `globals.css`, ni shadcn/ui : le projet est un canvas d'artboards `.dc.html` (HTML + styles inline + un `<helmet><style>` par écran).
Les « composants » sont donc des **motifs de balisage** à recopier à l'identique depuis l'artboard source indiqué ci-dessous, avec leurs classes d'état (`.bp`, `.bo`, `.ib`…). On ne réinvente jamais un motif qui existe.

## 1. Polices

| Rôle | Famille | Graisses autorisées |
|---|---|---|
| Display | Red Hat Display | 500 (grands chiffres, titres H1) · 800 (sur-titres, libellés de KPI, mots forts) |
| Body | Red Hat Display | 500 (par défaut) · 600 |
| Mono | Red Hat Mono | 500 (identifiants, n° client, n° de compte, codes, IP, raccourcis clavier) |

Chargement : auto-hébergées dans `wwwroot/fonts` (licence OFL, sources Fontsource). La CSP n'autorise que `font-src 'self'` : aucun chargement depuis Google Fonts. Red Hat Display est en version variable (graisses 300 à 900).

**Interdites** : Inter, Roboto, Open Sans, Arial, system-ui, et toute police par défaut du navigateur. Aucune graisse sous 500 pour le texte.

## 2. Couleur : une dominante, un accent

Orange exact : `#FF6A1F` (principal : boutons, barre active du graphique, accents) et `#FF8443` (le même orange au survol). Deux thèmes, choisis par le réglage du système (`prefers-color-scheme`) : un blanc net en clair, un noir profond en sombre. Les valeurs complètes sont dans `wwwroot/css/starbank.css` (§2).

```css
:root{                                   /* thème clair */
  --sb-orange:#FF6A1F; --sb-orange-survol:#FF8443;
  --sb-bg:#F6F6F8;  --sb-surface:#FFFFFF;  --sb-surface-2:#F3F3F6;  --sb-hover:#ECECF1;
  --sb-ink:#16161D; --sb-ink-2:#4B4B57;    --sb-ink-3:#686874;
  /* Accent : orange en fond, UNE action principale par zone (texte #0C0C0C à 6,8:1). */
  --sb-accent:#FF6A1F; --sb-accent-hover:#FF8443; --sb-on-accent:#0C0C0C;
  /* L'orange posé en texte, en contour de focus ou en bordure active : orange brûlé (5,2:1 sur blanc). */
  --sb-accent-texte:#C2410C; --sb-accent-texte-hover:#9A3412;
  --sb-degrade:linear-gradient(90deg,#FF6A1F,#FF8443);        /* décors seulement */
  --sb-degrade-texte:linear-gradient(90deg,#C2410C,#E8590C);  /* gros titres seulement */
  /* Teintes d'état : jamais décoratives, toujours porteuses de sens */
  --sb-ok:#E3F3E6;   --sb-ok-ink:#17462A;
  --sb-warn:#FFF1D6; --sb-warn-ink:#5C3D00;
  --sb-err:#B42318;  --sb-err-bg:rgba(180,35,24,.08);
}
@media (prefers-color-scheme: dark){ :root{   /* thème sombre */
  --sb-bg:#0C0C0C;         /* fond de page (et texte posé sur l'orange) */
  --sb-surface:#171717;    /* cartes, barre latérale */
  --sb-surface-2:#1F1F1F;  /* champs, pastilles, éléments posés sur une carte */
  --sb-hover:#242424;      /* survol */
  --sb-ink:#F5F5F5; --sb-ink-2:#B8B8B8; --sb-ink-3:#8F8F8F;
  --sb-accent-texte:#FF6A1F; --sb-accent-texte-hover:#FF8443;  /* lisible sur le noir (6,3:1) */
  --sb-degrade-texte:linear-gradient(90deg,#FF6A1F,#FF8443);
  --sb-err:#F87171;
}}
```

- Sur l'orange, le texte est toujours `#0C0C0C` (`--sb-on-accent`) : le blanc tombe à 2,9:1.
- Un texte, un contour ou une bordure en orange passe par `--sb-accent-texte`, jamais par `--sb-accent` (2,9:1 sur blanc).
- Le dégradé `--sb-degrade` ne porte jamais de texte.

Le logo existe en deux fichiers : `wwwroot/img/logo-starbank.svg` (texte foncé, pour le thème clair) et `logo-starbank-sombre.svg` (texte clair). L'anneau porte le dégradé orange. Ils s'insèrent avec `<picture>` et une `<source media="(prefers-color-scheme: dark)">`. L'étoile est découpée par un masque, sans liseré peint, donc le logo reste net sur n'importe quel fond.

- **Une seule** action en accent par zone visible.
- Les teintes d'état ne servent qu'aux statuts, aux alertes et aux résultats. Jamais comme fond décoratif.
- **Interdit** : les dégradés violets ou indigo sur fond blanc. Plus largement, aucun violet ni indigo.

## 3. Espacement : un rythme de 8 px

Valeurs autorisées : `8 · 16 · 24 · 32 · 48 · 64`. Rien d'autre pour les marges, les paddings et les gaps.

- Page : padding 24 · écart entre blocs 24
- Carte : padding 24 · écart interne 16
- Contrôles : hauteur 48 (champs, boutons) · 40 (filtres compacts) · ligne de tableau **56**

## 4. Échelle typographique : des extrêmes

On saute de ×3 en taille ou on oppose les graisses 200 et 800. Jamais de petits écarts (×1,25 ou ×1,5).

| Niveau | Taille | Graisse | Usage |
|---|---|---|---|
| caption | 12 | 800, capitales, espacement 2 px | sur-titres, libellés de KPI, en-têtes de section de menu |
| body | 16 | 400 / 500 | texte courant, cellules, menus |
| display | 48 | 200 | H1 de page, chiffres clés |
| hero | 144 | 200 | uniquement pour un chiffre héros isolé (rare) |

Les titres de carte sont en 16 / 800. La hiérarchie vient de la graisse, pas d'une taille intermédiaire.

## 5. Formes, ombres, densité

- Rayons (multiples de 8) : carte **24** · bloc interne **16** · champ **16** · bouton, filtre et puce en **pilule (999)** · bouton-icône **rond**.
- Bordures : aucune sur les cartes. Un trait de 1 px `rgba(255,255,255,.12)` seulement sur les boutons secondaires et les filtres inactifs.
- Ombres : **aucune** sur les cartes. Une seule ombre, `0 24px 64px rgba(0,0,0,.6)`, réservée à ce qui flotte (fenêtre, infobulle, menu).
- Densité : barre latérale de 264 px · élément de menu de 48 px · cartes de 24 px de padding · lignes de tableau de 56 px.

## 6. Inventaire des composants existants

Source = l'artboard où le motif est défini. On le recopie avec ses classes.

| Composant | Source | Classes / « props » clés |
|---|---|---|
| Bouton principal (pilule orange + rond noir ↗) | `project/Main.dc.html`, `project/Fiche-client.dc.html` | `.bp .tr` · hauteur 48–60 · fond accent · texte on-accent 700 |
| Bouton secondaire (contour) | `project/Fiche-client.dc.html` | `.bo .tr` · contour 1 px blanc à 14 % · transparent |
| Bouton-icône rond | `project/Liste-clients.dc.html` (en-tête) | `.ib .tr` · 48×48 · `aria-label` obligatoire |
| Flèche ↗ en cercle (lien de ligne) | `project/Liste-clients.dc.html` | `.ra .tr` · 42×42 · devient orange au survol |
| Champ de saisie | `project/Main.dc.html` | `.fld .tr` · hauteur 56 · rayon 16 · anneau orange au focus |
| Champ avec icône / suffixe | `project/Liste-clients.dc.html` (recherche), `project/Ouvrir-compte.dc.html` (montant) | `.fld` ou `.fw` (focus-within) |
| Code à 6 chiffres | `project/Main.dc.html` | grille de 6 `.fld` |
| Interrupteur | `project/Main.dc.html` | `role="switch"`, `aria-checked` |
| Filtres en pilule | `project/Liste-clients.dc.html` | `.fp .tr` · actif = fond blanc, texte noir |
| Onglets segmentés | `project/Fiche-client.dc.html` | `role="tablist"` · conteneur noir en pilule · `.tb` |
| Puce de statut | `project/Liste-clients.dc.html` | Actif = ok · Gelé = err · Sans accès = contour |
| Bande de chiffres clés | `project/Liste-clients.dc.html`, `project/Tableau-de-bord.dc.html` | `.sb-kpis` · une seule carte, cellules séparées par un trait |
| Tableau de données | `project/Liste-clients.dc.html` | `.t` · séparateurs 1 px · survol de ligne |
| Liste d'opérations | `project/Fiche-client.dc.html` | `.op` · icône ronde + libellé + montant |
| Cartes de choix (radio) | `project/Ouvrir-compte.dc.html` | `role="radio"` · `.tc` |
| Indicateur d'étapes | `project/Ouvrir-compte.dc.html` | `<ol>` en pilule, étape courante en blanc |
| Fenêtre de confirmation | `project/Ouvrir-compte.dc.html` | `role="dialog" aria-modal` · voile `rgba(0,0,0,.66)` |
| Barre latérale + barre supérieure | `project/Tableau-de-bord.dc.html` | `.sb-side`, `.sb-top` · `.np` au survol · un seul élément `aria-current` |

## 7. Nouveaux composants (introduits avec le tableau de bord)

Chacun est défini une fois dans `project/Tableau-de-bord.dc.html`, puis recopié.

| Composant | Pourquoi il est nouveau |
|---|---|
| Barre latérale (`.sb-side`) | Le socle prévoit un menu latéral filtré par rôle. Elle remplace la navigation en pilule. |
| Barre supérieure (`.sb-top`) | Fil d'Ariane, actions globales et utilisateur. |
| Bande de KPI (`.sb-kpis`) | Plusieurs chiffres dans **une seule** carte avec séparateurs, au lieu de cartes côte à côte. |
| Histogramme interactif | Barres + infobulle au survol. |
| Squelette de chargement (`.sk`) | État de chargement. |
| Bandeau d'erreur | État d'erreur, avec référence d'incident et bouton Réessayer. |
| Bouton danger | Défini dans `project/Action-sensible.dc.html` : uniquement pour une décision irréversible et négative (rejeter, désactiver). |
| Notification flottante | Confirmation d'une action sensible. |

## 8. Interdits

- Trois cartes arrondies de même taille côte à côte.
- Les héros où tout est centré.
- Les ombres à 0,1 d'opacité posées sur tous les éléments.
- Un deuxième style de bouton principal.
- Les emoji comme icônes (seulement des SVG au trait).

## 9. Écarts connus dans les écrans existants

Corrigés le 15/12/2026 : Main, Liste-clients, Fiche-client et Ouvrir-compte utilisent maintenant la barre latérale, les variables `--sb-*`, le rythme de 8 px, des cartes arrondies à 24 px et la police mono pour les identifiants. Plus aucun écran n'aligne trois cartes pastel côte à côte.

Écart restant, assumé : les teintes d'état (sauge, beurre, rouge) en plus de l'accent orange, uniquement pour signaler un statut (§2).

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
