#!/bin/sh
# Crée l'autorité interne StarLab et le certificat TLS d'api-bancaire (10.10.20.20). Une fois, par felix :
#   sh creer-certificat.sh /opt/starlab/db/starbank
# Résultat :
#   <dossier>/ca/ca.key        clé de l'autorité : ne quitte pas ce dossier, n'est montée dans aucun conteneur
#   <dossier>/ca/ca.crt        à faire reconnaître par le back-office (intranet-rh)
#   <dossier>/tls/api-bancaire.crt et .key   montés dans api-bancaire-tls
# Ne remplace rien d'existant. Demande OpenSSL 3.
set -eu

dossier=${1:?usage : sh creer-certificat.sh <dossier>}
umask 077
mkdir -p "$dossier/ca" "$dossier/tls"
cd "$dossier"

if [ -e ca/ca.key ] || [ -e tls/api-bancaire.key ]; then
    echo "Une clé existe déjà dans $dossier : rien n'est remplacé." >&2
    exit 1
fi

temp=$(mktemp -d)
trap 'rm -rf "$temp"' EXIT

cat > "$temp/ca.ext" <<'EOF'
basicConstraints=critical,CA:TRUE,pathlen:0
keyUsage=critical,keyCertSign,cRLSign
subjectKeyIdentifier=hash
EOF
cat > "$temp/serveur.ext" <<'EOF'
basicConstraints=critical,CA:FALSE
keyUsage=critical,digitalSignature
extendedKeyUsage=serverAuth
subjectAltName=IP:10.10.20.20,DNS:api-bancaire
authorityKeyIdentifier=keyid
EOF

# Autorité : 5 ans.
openssl req -new -newkey ec -pkeyopt ec_paramgen_curve:P-256 -nodes \
    -subj "/CN=StarLab CA interne" -keyout ca/ca.key -out "$temp/ca.csr"
openssl x509 -req -in "$temp/ca.csr" -key ca/ca.key -days 1825 -extfile "$temp/ca.ext" -out ca/ca.crt

# Serveur : 825 jours, adresse 10.10.20.20.
openssl req -new -newkey ec -pkeyopt ec_paramgen_curve:P-256 -nodes \
    -subj "/CN=api-bancaire" -keyout tls/api-bancaire.key -out "$temp/serveur.csr"
openssl x509 -req -in "$temp/serveur.csr" -CA ca/ca.crt -CAkey ca/ca.key -CAcreateserial -CAserial "$temp/ca.srl" \
    -days 825 -extfile "$temp/serveur.ext" -out tls/api-bancaire.crt

openssl verify -CAfile ca/ca.crt tls/api-bancaire.crt
openssl x509 -in tls/api-bancaire.crt -noout -subject -enddate -ext subjectAltName
