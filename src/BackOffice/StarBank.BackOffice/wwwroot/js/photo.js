// StarBank · photo de l'employé : aperçu, recadrage en carré et allègement avant l'envoi (JavaScript natif, aucun script inline).
// L'image est redessinée : la position GPS et les autres informations cachées d'une photo de téléphone ne partent pas.
// Sans JavaScript, le fichier part tel quel et le serveur vérifie sa taille et son format.
(function () {
  'use strict';
  var COTE = 512;
  var form = document.querySelector('[data-sb-photo]');
  if (!form || !window.createImageBitmap || !window.DataTransfer) return;
  var champ = form.querySelector('input[type="file"]');
  var actuelle = form.querySelector('[data-sb-photo-actuelle]');
  var apercu = form.querySelector('[data-sb-photo-apercu]');
  var etat = form.querySelector('[data-sb-photo-etat]');
  var envoi = form.querySelector('[data-sb-photo-envoi]');
  var aide = etat.textContent;
  var tour = 0;

  function montrer(pret, message) {
    apercu.hidden = !pret;
    actuelle.hidden = pret;
    envoi.hidden = !pret;
    etat.textContent = message;
  }
  montrer(false, aide);

  champ.addEventListener('change', function () {
    var fichier = champ.files[0];
    var n = ++tour; // un second choix pendant la lecture du premier : seul le dernier compte
    if (!fichier) return;
    montrer(false, 'Préparation de la photo…');
    createImageBitmap(fichier).then(function (image) {
      if (n !== tour) return;
      var cote = Math.min(image.width, image.height);
      var dessin = apercu.getContext('2d');
      dessin.fillStyle = '#fff'; // fond d'un PNG transparent
      dessin.fillRect(0, 0, COTE, COTE);
      dessin.imageSmoothingQuality = 'high';
      dessin.drawImage(image, (image.width - cote) / 2, (image.height - cote) / 2, cote, cote, 0, 0, COTE, COTE);
      image.close();
      apercu.toBlob(function (octets) {
        if (n !== tour) return;
        var boite = new DataTransfer();
        boite.items.add(new File([octets], 'photo.jpg', { type: 'image/jpeg' }));
        champ.files = boite.files;
        montrer(true, 'Voici le résultat. Enregistrez la photo pour la garder.');
      }, 'image/jpeg', 0.88);
    }).catch(function () {
      if (n !== tour) return;
      champ.value = '';
      montrer(false, 'Cette image ne peut pas être lue. Choisissez une photo JPEG, PNG ou WebP.');
    });
  });
})();
