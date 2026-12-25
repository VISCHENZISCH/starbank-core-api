// StarBank · fenêtres de confirmation et notifications (JavaScript natif, aucun script inline).
// Les fenêtres sont rendues ouvertes par le serveur : ce script se limite au confort clavier.
(function () {
  'use strict';

  function ouvrir(voile) {
    var fenetre = voile.querySelector('[role="dialog"]');
    if (!fenetre) return;
    // D'abord le champ en erreur, puis le premier champ, puis les boutons de la fenêtre : la croix ne vient qu'en dernier.
    var cible = ['[autofocus]', '[aria-invalid="true"]', 'textarea, input:not([type="hidden"]), select', '.fenetre-pied a[href], .fenetre-pied button', '.sb-rangee a[href], .sb-rangee button', 'button, a[href]']
      .reduce(function (trouve, choix) { return trouve || fenetre.querySelector(choix); }, null);
    (cible || fenetre).focus();

    voile.addEventListener('keydown', function (e) {
      if (e.key === 'Escape' && voile.dataset.sbFermer) {
        e.preventDefault();
        window.location.assign(voile.dataset.sbFermer);
      }
      if (e.key !== 'Tab') return;
      // Le focus reste dans la fenêtre (aria-modal).
      var focusables = fenetre.querySelectorAll('a[href], button:not([disabled]), input:not([type="hidden"]):not([disabled]), textarea, select');
      if (focusables.length === 0) return;
      var premier = focusables[0], dernier = focusables[focusables.length - 1];
      if (e.shiftKey && document.activeElement === premier) { e.preventDefault(); dernier.focus(); }
      else if (!e.shiftKey && document.activeElement === dernier) { e.preventDefault(); premier.focus(); }
    });
  }

  function brancherToast(toast) {
    var fermer = toast.querySelector('[data-sb-toast-fermer]');
    var retirer = function () { toast.remove(); };
    if (fermer) fermer.addEventListener('click', retirer);
    window.setTimeout(retirer, 6000);
  }

  // Jeton antiforgery sur les requêtes htmx non GET.
  document.addEventListener('htmx:configRequest', function (e) {
    var meta = document.querySelector('meta[name="sb-csrf"]');
    if (meta && e.detail.verb !== 'get') e.detail.headers['X-CSRF-TOKEN'] = meta.content;
  });

  // Un filtre ou une page de résultats qui échoue : sans cela, htmx ne change rien et le clic paraît ignoré.
  function signalerEchec(e, texte) {
    var cible = e.detail.target || document.querySelector('main');
    if (!cible) return;
    effacerEchec(cible);
    var alerte = document.createElement('div');
    alerte.className = 'alerte-err';
    alerte.setAttribute('role', 'alert');
    alerte.setAttribute('data-sb-echec', '');
    alerte.textContent = texte;
    cible.prepend(alerte);
  }
  function effacerEchec(cible) {
    cible.querySelectorAll('[data-sb-echec]').forEach(function (a) { a.remove(); });
  }

  document.addEventListener('htmx:responseError', function (e) {
    var statut = e.detail.xhr.status;
    signalerEchec(e, statut === 429 ? 'Trop de demandes. Patientez une minute avant de réessayer.'
      : statut === 503 ? "L'API Core ne répond pas. Les résultats affichés ne sont pas à jour : réessayez dans un instant."
      : 'La demande a échoué (' + statut + '). Les résultats affichés ne sont pas à jour : réessayez ou rechargez la page.');
  });
  document.addEventListener('htmx:sendError', function (e) {
    signalerEchec(e, 'Le back-office est injoignable. Vérifiez la connexion du poste, puis réessayez.');
  });
  document.addEventListener('htmx:timeout', function (e) {
    signalerEchec(e, "Le back-office n'a pas répondu à temps. Réessayez dans un instant.");
  });

  function initialiser(racine) {
    racine.querySelectorAll('[data-sb-fenetre]').forEach(ouvrir);
    racine.querySelectorAll('[data-sb-toast]').forEach(brancherToast);
  }

  // Temps restant avant la fermeture de la session (mêmes règles que ConstructeurMenu.Session). Compté depuis l'arrivée de la page :
  // une horloge de poste mal réglée ne fausse rien.
  function suivreSession(bloc) {
    var duree = Number(bloc.dataset.duree);
    if (!bloc.dataset.secondes || !duree) return;
    var fin = Date.now() + Number(bloc.dataset.secondes) * 1000;
    function afficher() {
      var s = Math.max(0, Math.floor((fin - Date.now()) / 1000));
      var bientot = s <= 1800;
      bloc.dataset.bientot = bientot ? 'oui' : 'non';
      bloc.querySelector('.session-libelle').textContent = s === 0 ? 'Session' : bientot ? 'Session bientôt fermée' : 'Fin de session dans';
      bloc.querySelector('.session-heure').textContent = s === 0 ? 'Expirée'
        : s >= 3600 ? Math.floor(s / 3600) + ' h ' + String(Math.floor(s % 3600 / 60)).padStart(2, '0') : Math.ceil(s / 60) + ' min';
      bloc.querySelector('.session-reste').setAttribute('stroke-dasharray', Math.min(100, s * 100 / duree) + ' 100');
    }
    setInterval(afficher, 10000);
    document.addEventListener('visibilitychange', afficher);
  }

  // Écran étroit : le menu défile sur une ligne, la page en cours doit y être visible.
  function montrerPageCourante() {
    var nav = document.querySelector('.sb-nav');
    var lien = nav && nav.querySelector('[aria-current="page"]');
    if (lien && nav.scrollWidth > nav.clientWidth) nav.scrollLeft += lien.getBoundingClientRect().left - nav.getBoundingClientRect().left - 10;
  }

  document.addEventListener('DOMContentLoaded', function () {
    initialiser(document);
    montrerPageCourante();
    document.querySelectorAll('[data-sb-session]').forEach(suivreSession);
  });
  document.addEventListener('htmx:afterSettle', function (e) { initialiser(e.target); });
})();
