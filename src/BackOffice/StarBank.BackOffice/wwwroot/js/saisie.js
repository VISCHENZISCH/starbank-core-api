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
      bouton.setAttribute('aria-label', visible ? 'Afficher le mot de passe' : 'Masquer le mot de passe');
      champ.focus();
    });
  });

  // Code à 6 chiffres : passage automatique, retour arrière, collage du code entier.
  document.querySelectorAll('[data-sb-code]').forEach(function (grille) {
    var cases = Array.prototype.slice.call(grille.querySelectorAll('input'));
    function remplir(depuis, texte) {
      var chiffres = texte.replace(/\D/g, '').split('');
      for (var i = depuis; i < cases.length && chiffres.length; i++) cases[i].value = chiffres.shift();
      var suivante = cases.find(function (c) { return c.value === ''; });
      (suivante || cases[cases.length - 1]).focus();
    }
    cases.forEach(function (c, i) {
      c.addEventListener('input', function () {
        if (c.value.length > 1) { remplir(i, c.value); return; }
        c.value = c.value.replace(/\D/g, '');
        if (c.value && i < cases.length - 1) cases[i + 1].focus();
      });
      c.addEventListener('keydown', function (e) {
        if (e.key === 'Backspace' && c.value === '' && i > 0) { cases[i - 1].focus(); cases[i - 1].value = ''; e.preventDefault(); }
        if (e.key === 'ArrowLeft' && i > 0) { cases[i - 1].focus(); e.preventDefault(); }
        if (e.key === 'ArrowRight' && i < cases.length - 1) { cases[i + 1].focus(); e.preventDefault(); }
      });
      c.addEventListener('paste', function (e) {
        var texte = (e.clipboardData || window.clipboardData).getData('text');
        if (!texte) return;
        e.preventDefault();
        remplir(i, texte);
      });
    });
  });
})();
