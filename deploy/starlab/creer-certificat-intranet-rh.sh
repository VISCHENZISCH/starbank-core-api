#!/bin/sh
# Prépare les fichiers du back-office (intranet-rh, 10.10.30.10). Une fois, par felix, après creer-certificat.sh :
#   sh creer-certificat-intranet-rh.sh /opt/starlab/db/starbank
# Résultat, dans <dossier>/back-office/ :
#   tls/intranet-rh.crt et .key   certificat de https://10.10.30.10/, signé par l'autorité interne existante
#   ca.crt                        copie publique de l'autorité, lisible par le back-office
# Ne remplace rien d'existant. Demande OpenSSL 3.
set -eu

dossier=${1:?usage : sh creer-certificat-intranet-rh.sh <dossier>}
umask 077
cd "$dossier"

if [ ! -f ca/ca.key ] || [ ! -f ca/ca.crt ]; then
    echo "Autorité absente de $dossier/ca : lancer d'abord creer-certificat.sh." >&2
    exit 1
fi
if [ -e back-office/tls/intranet-rh.key ]; then
    echo "Une clé existe déjà dans $dossier/back-office/tls : rien n'est remplacé." >&2
    exit 1
fi
mkdir -p back-office/tls

temp=$(mktemp -d)
trap 'rm -rf "$temp"' EXIT

# localhost : pour ouvrir le back-office à travers un tunnel depuis son propre poste.
cat > "$temp/serveur.ext" <<'EOF'
basicConstraints=critical,CA:FALSE
keyUsage=critical,digitalSignature
extendedKeyUsage=serverAuth
subjectAltName=IP:10.10.30.10,DNS:intranet-rh,DNS:localhost
authorityKeyIdentifier=keyid
EOF

openssl req -new -newkey ec -pkeyopt ec_paramgen_curve:P-256 -nodes \
    -subj "/CN=intranet-rh" -keyout back-office/tls/intranet-rh.key -out "$temp/serveur.csr"
openssl x509 -req -in "$temp/serveur.csr" -CA ca/ca.crt -CAkey ca/ca.key -CAcreateserial -CAserial "$temp/ca.srl" \
    -days 825 -extfile "$temp/serveur.ext" -out back-office/tls/intranet-rh.crt

# Le back-office tourne sans root et sans capacité : il ne peut lire qu'un fichier ouvert à tous. Un certificat
# d'autorité est public ; le dossier parent reste fermé sur le VPS.
cp ca/ca.crt back-office/ca.crt
chmod 644 back-office/ca.crt

openssl verify -CAfile ca/ca.crt back-office/tls/intranet-rh.crt
openssl x509 -in back-office/tls/intranet-rh.crt -noout -subject -enddate -ext subjectAltName
