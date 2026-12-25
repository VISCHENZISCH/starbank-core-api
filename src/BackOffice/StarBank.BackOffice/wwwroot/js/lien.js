// StarBank · choix du mot de passe avec le lien reçu par e-mail (JavaScript natif, aucun script inline).
// Le jeton est après « # » : le navigateur ne l'envoie pas en ouvrant la page. On le range dans le formulaire,
// puis on l'efface de la barre d'adresse et de l'historique.
(function () {
  'use strict';

  var champ = document.getElementById('Jeton');
  if (!champ) return;
  var jeton = location.hash.slice(1);
  if (jeton) {
    champ.value = jeton;
    history.replaceState(null, '', location.pathname);
  }
  document.querySelector('[data-sb-lien-absent]').hidden = champ.value !== '';
})();
