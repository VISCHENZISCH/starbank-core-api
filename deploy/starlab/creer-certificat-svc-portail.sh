#!/bin/sh
# Prépare le certificat du portail client (svc-portail, 10.10.60.10). Une fois, par felix, après creer-certificat.sh :
#   sh creer-certificat-svc-portail.sh /opt/starlab/db/starbank
# Résultat, dans <dossier>/portail/ :
#   tls/svc-portail.crt et .key   certificat de https://10.10.60.10:8443/, signé par l'autorité interne existante
#   ca.crt                        copie publique de l'autorité, pour server-web
# Ne remplace rien d'existant. Demande OpenSSL 3.
set -eu

dossier=${1:?usage : sh creer-certificat-svc-portail.sh <dossier>}
umask 077
cd "$dossier"

if [ ! -f ca/ca.key ] || [ ! -f ca/ca.crt ]; then
    echo "Autorité absente de $dossier/ca : lancer d'abord creer-certificat.sh." >&2
    exit 1
fi
if [ -e portail/tls/svc-portail.key ]; then
    echo "Une clé existe déjà dans $dossier/portail/tls : rien n'est remplacé." >&2
    exit 1
fi
mkdir -p portail/tls

temp=$(mktemp -d)
trap 'rm -rf "$temp"' EXIT

# Le nom compte : nginx ne sait pas vérifier un certificat par son adresse IP (proxy_ssl_name svc-portail, côté site).
cat > "$temp/serveur.ext" <<'EOF'
basicConstraints=critical,CA:FALSE
keyUsage=critical,digitalSignature
extendedKeyUsage=serverAuth
subjectAltName=DNS:svc-portail,IP:10.10.60.10
authorityKeyIdentifier=keyid
EOF

openssl req -new -newkey ec -pkeyopt ec_paramgen_curve:P-256 -nodes \
    -subj "/CN=svc-portail" -keyout portail/tls/svc-portail.key -out "$temp/serveur.csr"
openssl x509 -req -in "$temp/serveur.csr" -CA ca/ca.crt -CAkey ca/ca.key -CAcreateserial -CAserial "$temp/ca.srl" \
    -days 825 -extfile "$temp/serveur.ext" -out portail/tls/svc-portail.crt

cp ca/ca.crt portail/ca.crt
chmod 644 portail/ca.crt

openssl verify -CAfile ca/ca.crt portail/tls/svc-portail.crt
openssl x509 -in portail/tls/svc-portail.crt -noout -subject -enddate -ext subjectAltName
