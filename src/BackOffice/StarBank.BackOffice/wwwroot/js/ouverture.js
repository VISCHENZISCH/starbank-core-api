// StarBank · confort de saisie de l'ouverture de compte (JavaScript natif, aucun script inline).
// Sans JavaScript, le formulaire reste entièrement utilisable : le serveur recalcule tout à la vérification.
(function () {
  'use strict';

  var formulaire = document.querySelector('[data-sb-ouverture]');
  if (!formulaire) return;

  var depot = formulaire.querySelector('[data-sb-champ-depot]');
  var intitule = formulaire.querySelector('[data-sb-champ-intitule]');
  var recap = function (nom) { return document.querySelector('[data-sb-recap="' + nom + '"]'); };

  // « 50000 » → « 50 000 F » (espace insécable entre milliers, comme le serveur).
  function francs(texte) {
    var chiffres = String(texte).replace(/[\s\u00A0\u202F]/g, '').replace(/[fF]$/, '');
    if (!/^\d{1,12}$/.test(chiffres)) return '—';
    return chiffres.replace(/^0+(?=\d)/, '').replace(/\B(?=(\d{3})+(?!\d))/g, '\u00A0') + ' F';
  }

  function majRecap() {
    var type = formulaire.querySelector('input[name="Type"]:checked');
    var origine = formulaire.querySelector('input[name="Origine"]:checked');
    if (recap('montant') && depot) recap('montant').textContent = francs(depot.value);
    if (recap('type') && type) recap('type').textContent = type.dataset.sbLibelle;
    if (recap('origine') && origine) recap('origine').textContent = origine.dataset.sbCourt;
    if (recap('intitule') && intitule) recap('intitule').textContent = intitule.value.trim() || '—';
  }

  // Montants rapides : visibles seulement quand ce script tourne.
  var rapides = formulaire.querySelector('[data-sb-rapides]');
  if (rapides && depot) {
    rapides.hidden = false;
    rapides.querySelectorAll('[data-sb-montant]').forEach(function (bouton) {
      bouton.addEventListener('click', function () {
        depot.value = bouton.dataset.sbMontant.replace(/\B(?=(\d{3})+(?!\d))/g, ' ');
        depot.focus();
        majRecap();
      });
    });
  }

  // Changer de type reprend l'intitulé par défaut, sauf si l'employé l'a déjà modifié.
  formulaire.querySelectorAll('input[name="Type"]').forEach(function (radio) {
    radio.addEventListener('change', function () {
      if (!intitule) return;
      var parDefaut = Array.prototype.some.call(formulaire.querySelectorAll('input[name="Type"]'), function (r) {
        return r.dataset.sbIntitule === intitule.value.trim();
      });
      if (parDefaut || intitule.value.trim() === '') intitule.value = radio.dataset.sbIntitule;
    });
  });

  formulaire.addEventListener('input', majRecap);
  formulaire.addEventListener('change', majRecap);
})();
