// StarBank · fenêtres de confirmation et notifications (JavaScript natif, aucun script inline).
// Les fenêtres sont rendues ouvertes par le serveur : ce script se limite au confort clavier.
(function () {
  'use strict';

  function ouvrir(voile) {
    var fenetre = voile.querySelector('[role="dialog"]');
    if (!fenetre) return;
    var cible = fenetre.querySelector('[autofocus], textarea, input:not([type="hidden"]), select, button, a[href]');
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

  function initialiser(racine) {
    racine.querySelectorAll('[data-sb-fenetre]').forEach(ouvrir);
    racine.querySelectorAll('[data-sb-toast]').forEach(brancherToast);
  }

  document.addEventListener('DOMContentLoaded', function () { initialiser(document); });
  document.addEventListener('htmx:afterSettle', function (e) { initialiser(e.target); });
})();
