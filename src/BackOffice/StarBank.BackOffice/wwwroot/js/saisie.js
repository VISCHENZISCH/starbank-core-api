// StarBank · confort de saisie de l'écran de connexion (JavaScript natif, aucun script inline).
// Sans JavaScript, le formulaire reste entièrement utilisable.
(function () {
  'use strict';

  // Œil : afficher / masquer le mot de passe.
  document.querySelectorAll('[data-sb-oeil]').forEach(function (bouton) {
    var champ = document.getElementById(bouton.getAttribute('aria-controls'));
    if (!champ) return;
    bouton.addEventListener('click', function () {
      var visible = champ.type === 'text';
      champ.type = visible ? 'password' : 'text';
      bouton.setAttribute('aria-pressed', visible ? 'false' : 'true'); // l'icône suit : œil barré masqué, œil ouvert lisible
      bouton.setAttribute('aria-label', visible ? 'Afficher le mot de passe' : 'Masquer le mot de passe');
      champ.focus();
    });
  });
})();
