# Registar povezanih lica – poslovni korisnički vodič

**Namijenjeno:** zaposlenicima Banke koji koriste Registar povezanih lica, poslovnim administratorima i kolegama zaduženim za regulatorno izvještavanje.  
**Posljednja revizija vodiča:** 22.12.2026.  
**Obuhvat:** funkcionalnosti dostupne u pregledanoj razvojnoj verziji. Dostupnost pojedinih radnji zavisi od dodijeljenih prava, otvorenosti perioda i dostupnosti bankovnih izvora podataka. Verziju instaliranu u svom okruženju provjerite na stranici **Novosti u verziji**.

## Sadržaj

1. Svrha i osnovni pojmovi
2. Prijava, navigacija i korisničke role
3. Zajednički način rada
4. Pravna lica
5. Fizička lica i porodične veze
6. Verifikacija zapisa
7. Excel uvoz i izvoz
8. Kapital
9. Limiti
10. Regulatorno izvještavanje
11. Notifikacije
12. Upravljanje periodom
13. Poslovna administracija
14. Najčešća pitanja i podrška
15. Kontrolne liste za poslovne korisnike
16. Funkcionalnosti u pripremi

## 1. Svrha i osnovni pojmovi

Registar povezanih lica omogućava centralnu evidenciju fizičkih i pravnih lica čija je povezanost relevantna za poslovanje Banke. Zamjenjuje odvojeno vođenje evidencija kroz različite radne datoteke, uz kontrolu pristupa, verifikaciju, praćenje promjena i pripremu regulatornih izvještaja.

U aplikaciji se evidentira poslovno utvrđena povezanost. Aplikacija provjerava ispravnost i potpunost unosa, ali ne donosi poslovnu odluku o tome da li je lice povezano, niti zamjenjuje važeće interne procedure ili regulatorne upute.

| Pojam | Značenje u aplikaciji |
|---|---|
| Pravno lice (PL) | Organizacija ili drugo pravno lice koje se evidentira u Registru. |
| Fizičko lice (FL) | Zaposlenik, član porodice ili drugo fizičko lice koje ispunjava poslovne kriterije za evidenciju. |
| Osnov povezanosti | Osnov prema važećoj poslovnoj klasifikaciji i šifrarniku. Odaberite odgovarajući zakonski osnov prema uputama odgovornog sektora. |
| Osnov posebnog odnosa | Dodatna kategorija fizičkog lica, npr. član Uprave, NKF, prokurista ili član uže porodice. Nije isto što i osnov povezanosti. |
| Rezidentnost | Određuje koji identifikacioni podaci se unose. |
| JMBG / porezni broj | Identifikator fizičkog odnosno pravnog lica, kada je primjenjiv. |
| FBA ID | Identifikacioni broj za nerezidentno lice prema odgovarajućoj bankovnoj evidenciji. Ne izmišljajte ga i ne zamjenjujte brojem pasoša. |
| Matični broj klijenta | Interni identifikator za povezivanje s bankovnim podacima, gdje je primjenjivo. |
| GCC | Oznaka grupe povezanih klijenata iz bankovnog izvora; odabire se odgovarajuća postojeća grupa. |
| DPD | Broj dana kašnjenja; koristi se u FBA izvještaju ako je podatak dostupan. |
| Šifrarnik | Kontrolisana lista vrijednosti dostupnih korisniku u formi ili Excel predlošku. |
| Verifikacija | Potvrda drugog ovlaštenog korisnika da je zapis provjeren. |
| Izvještajni period | Datum ili mjesec na koji se izvještaj odnosi, različit od datuma kada je izvještaj generisan. |

## 2. Prijava, navigacija i korisničke role

### 2.1. Prijava

1. Otvorite odobrenu adresu Registra u poslovnom pregledniku unutar odgovarajućeg mrežnog okruženja Banke.
2. Prijavite se službenim korisničkim identitetom prema uobičajenoj proceduri Banke. Ako već imate važeću centralnu prijavu, aplikacija vas može automatski prepoznati.
3. Nakon prijave otvara se **Pregled**. U bočnom meniju vidite područja koja su vam dostupna.
4. Klikom na korisnički profil provjerite svoj identitet i dodijeljene role.

| Okruženje | Namjena |
|---|---|
| [UAT](https://rpregister.cbswebuat.mbdom.rbbh) | Testiranje, obuka i provjera scenarija prije produkcijske upotrebe. Koristite isključivo odobrene testne podatke. |
| [PROD](https://rpregister.mbdom.rbbh) | Redovni poslovni rad nakon odobrenja produkcijskog korištenja. |

Ako prijava ne uspije, ne dijelite lozinku ili pristupni token. Provjerite koristite li ispravnu adresu i poslovnu mrežu, zatim kontaktirajte podršku.

### 2.2. Navigacija

| Stavka menija | Za šta se koristi |
|---|---|
| Pregled | Polazna stranica i pristup modulima. |
| Pravna lica | Evidencija pravnih lica, verifikacija i Excel razmjena. |
| Fizička lica | Evidencija fizičkih lica, periodi povezanosti, stablo povezanosti i Excel razmjena. |
| Limiti | Pregled i održavanje limita za pravna lica. |
| Kapital | Evidencija osnovnog, regulatornog i dopunskog kapitala te prethodnih perioda. |
| Regulatorno izvještavanje | Generisanje ako imate odgovarajuću dozvolu, pregled arhive i preuzimanje izvještaja. |
| Notifikacije | Poslovne obavijesti i povezane radnje. |
| Korisnici, Zahtjevi za role, Katalog rola, Šifrarnici, Upravljanje periodom, Audit evidencija | Administrativne i kontrolne funkcije, prikazane prema pravima. |
| Korisnički vodič i Novosti u verziji | Pomoć i pregled novosti u instaliranoj verziji. |

U zaglavlju možete promijeniti jezik, svijetlu/tamnu temu, otvoriti profil ili se odjaviti. Ako ne vidite određeni modul ili akciju, najprije provjerite role; ne znači nužno da aplikacija ima grešku.

### 2.3. Ko šta može raditi?

U nastavku su tipične osnovne role. Konačna prava određuju aktivne role i dozvole u vašem profilu; administrator može održavati katalog rola. Više rola se može kombinovati kada je poslovno opravdano.

| Rola / pristup | Tipične radnje |
|---|---|
| Gost | Osnovni pregled poslovnih modula i dostupnih izvještaja. Bez unosa, izmjene i brisanja. |
| PL | Unos, izmjena i brisanje pravnih lica; verifikacija uz posebno pravilo četiri oka. |
| FL | Unos, izmjena i brisanje fizičkih lica; verifikacija uz pravilo četiri oka. |
| Kapital | Održavanje kapitala, generisanje regulatornih izvještaja i upravljanje periodom prema dozvolama. |
| Limiti | Održavanje limita. |
| HR | Uloga za HR potrebe; stvarni pregled i obrada notifikacija prema postavljenim dozvolama, bez automatskog prava izmjene FL. |
| Admin | Administrativne funkcije i poslovne radnje prema dodijeljenim pravima. Pravilo četiri oka ostaje na snazi. |
| IT Admin | Tehnički pristup za održavanje novosti u verziji prema dodijeljenim dozvolama. |

**Zahtjev za dodatnu rolu:** u zaglavlju ili na stranici **Moj profil** kliknite **Zatraži rolu**, odaberite potrebnu rolu, po potrebi navedite obrazloženje i pošaljite zahtjev. Na profilu pratite status. Odobrenje zahtjeva ne daje automatski pravo da verifikujete vlastiti zapis.

## 3. Zajednički način rada

### 3.1. Pronalaženje zapisa

- Koristite polje pretrage iznad tabele. Pretraga ne razlikuje velika i mala slova; pretraživa polja zavise od modula.
- Kod dužih lista koristite navigaciju između stranica ispod tabele.
- Prije kreiranja zapisa provjerite postoji li lice s istim identifikatorom ili nazivom.
- Oznaka „—” u tabeli može značiti da podatak nije evidentiran ili da nije primjenjiv; nije isto što i vrijednost 0 ili NE.

### 3.2. Akcije

| Akcija | Šta radi |
|---|---|
| Novi zapis | Otvara formu za novi unos. |
| Olovka – Uredi | Otvara formu postojećeg zapisa. |
| Potvrda – Verificiraj | Potvrđuje zapis kada su ispunjeni uslovi verifikacije. |
| Kanta – Obriši | Pokreće brisanje nakon potvrde. Pažljivo: u registrima lica i limita radnja može trajno ukloniti zapis. |
| Izvezi | Preuzima poslovne podatke u datoteku prema modulu. |
| Uvezi | Učitava popunjeni predložak. |
| Preuzmi predložak | Preuzima aktuelni obrazac za pripremu uvoza. |

### 3.3. Spremanje i validacija

Obavezna polja označena su zvjezdicom. Pojedina polja postaju obavezna ili neaktivna zavisno od prethodnog odabira. Aplikacija provjerava formu i dodatna poslovna pravila prilikom spremanja. Ako dobijete poruku o grešci, pročitajte je, ispravite navedeni podatak i tek onda ponovite radnju.

Ako je ishod nejasan (npr. prekinuta veza tokom spremanja), osvježite tabelu i pretražite zapis prije ponovnog unosa kako biste izbjegli duplikat.

## 4. Pravna lica

### 4.1. Novi zapis

1. Otvorite **Pravna lica** i provjerite da lice već nije evidentirano.
2. Kliknite **Novi zapis**.
3. Unesite ili pretražite naziv klijenta. Ako je dostupan bankovni izvor, pretražite po nazivu, poreznom ili matičnom broju i odaberite odgovarajući rezultat. Provjerite podatke koje aplikacija popuni.
4. Odaberite rezidentnost i unesite identifikatore prema tabeli ispod.
5. Odaberite **Osnov povezanosti**. Opis osnova prikazuje se prema šifrarniku; provjerite da odgovara poslovnom slučaju.
6. Unesite status povezanosti s Bankom, datum početka i po potrebi datum završetka povezanosti.
7. Odaberite odgovarajući GCC; kada je bankovna pretraga konfigurirana, odabir je obavezan. Veliku izloženost označite prema važećem poslovnom pravilu; automatsko označavanje još nije potvrđeno za ovu verziju.
8. Kliknite **Sačuvaj** i provjerite novi zapis u tabeli. Novi zapis je nacrt koji treba verifikovati drugi ovlašteni korisnik.

### 4.2. Značenje polja i pravila unosa

| Polje | Uputa |
|---|---|
| Naziv | Obavezan naziv lica; do 100 znakova. Provjerite podudaranje s bankovnom evidencijom kada je primjenjiva. |
| Rezidentnost | Obavezan odabir: rezident ili nerezident. |
| Porezni broj | Obavezan i validan za rezidenta (13 cifara s kontrolnom cifrom). Za nerezidenta se ne unosi. |
| Matični broj | Ako je primjenjiv, preuzmite stvarni identifikator iz bankovne evidencije. Nije zamjena za porezni broj. |
| FBA ID | Obavezan za nerezidenta, 1–10 cifara. Za rezidenta se ne unosi. |
| Osnov povezanosti | Obavezan izbor iz šifrarnika; trenutno jedan osnov po zapisu. |
| Povezano lice sa Bankom | Obavezan odabir DA/NE prema poslovnoj situaciji. |
| GCC | Odabir postojeće grupe iz bankovnog izvora. Obavezan kada je bankovni izvor konfiguriran; provjerite naziv i broj grupe. |
| Velika izloženost | Trenutno ručna oznaka; potvrđena automatika tek treba biti definisana. |
| Datum od | Obavezan datum početka važenja. |
| Datum do | Opcioni datum prestanka važenja; ne smije biti prije datuma od. |

Ako aplikacija odbije porezni broj iako ima ispravan format, moguće je da ne postoji odgovarajući klijent u bankovnoj evidenciji ili da se identifikatori ne podudaraju. Pri Excel uvozu rezidenta aplikacija posebno zahtijeva podudaranje s dostupnom bankovnom evidencijom. Ne koristite drugi identifikator kako biste zaobišli provjeru.

### 4.3. Izmjena i brisanje

Za izmjenu pronađite zapis, kliknite olovku, provjerite izmijenjene podatke i sačuvajte. Nakon izmjene provjerite rezultat i status u tabeli. Ako je samo prestala važiti povezanost, koristite odgovarajući datum završetka prema poslovnoj proceduri, a ne brisanje radi evidentiranja isteka.

**Brisanje trajno uklanja pravno lice iz registra.** Ako postoje povezani limiti, aplikacija blokira brisanje. Obratite se odgovornom sektoru radi poslovnog razrješenja; nemojte uklanjati limite samo da bi brisanje prošlo.

## 5. Fizička lica i porodične veze

### 5.1. Novi zapis – identitet

1. Otvorite **Fizička lica**, pretražite postojeće zapise i kliknite **Novi zapis**.
2. U prvom koraku unesite ime, prezime i rezidentnost.
3. Za rezidenta unesite stvarni i validni JMBG (13 cifara). Za nerezidenta unesite broj pasoša **i** FBA ID (1–10 cifara). Polja neprimjenjiva za odabranu rezidentnost nisu namijenjena unosu.
4. Kliknite **Nastavi** nakon što su podaci ispravni.

JMBG, pasoš i FBA ID provjeravaju se prema pravilima aplikacije, uključujući jedinstvenost. Nemojte unositi izmišljene identifikatore. Ako nedostaje stvarni podatak, zatražite uputu od odgovornog sektora.

### 5.2. Povezanost i period

U drugom koraku forme:

1. Odaberite **Osnov povezanosti** i **Osnov posebnog odnosa**.
2. Popunite DA/NE polja prema stvarnom poslovnom slučaju i važećim pravilima.
3. Unesite **Datum od**; **Datum do** može ostati prazan ako završetak nije poznat.
4. Ako evidentirate člana uže porodice, odaberite lice s kojim je povezano.
5. Kliknite **Sačuvaj**. Provjerite pojavu zapisa i status nacrta.

| Polje | Trenutno ponašanje u aplikaciji |
|---|---|
| Osnov povezanosti | Obavezan, jedan osnov po zapisu. |
| Osnov posebnog odnosa | Obavezan izbor iz aktivnih vrijednosti šifrarnika. |
| Identifikovani zaposlenik | Trenutno obavezan; za kategorije izvan uže porodice aplikacija zahtijeva DA. Predložena promjena još nije dio ovog vodiča kao gotova funkcionalnost. |
| Povezano lice sa Bankom | Obavezan odabir, osim automatski definisanih porodičnih vrijednosti. |
| U posebnom odnosu sa Bankom | Obavezan odabir prema poslovnom slučaju. |
| Poseban ugovor | Trenutno obavezan DA/NE. |
| Malus & Clawback | Trenutno obavezan DA/NE. |
| Nema članova porodice | Trenutno obavezan DA/NE. |
| Datum od / Datum do | Početak je obavezan, završetak opcioni i ne može prethoditi početku. |

Trenutni šifrarnik obuhvata kategorije član Nadzornog odbora, član Uprave, NKF, prokurista, B1 i član uže porodice povezanog lica. Koristite samo vrijednosti koje su stvarno dostupne u vašoj verziji. Dodatne kategorije su predmet poslovnog usaglašavanja.

### 5.3. Član uže porodice – konkretan postupak

1. Prvo evidentirajte povezano lice (npr. zaposlenika) ako već nije uneseno.
2. Kreirajte zaseban zapis za stvarnog člana porodice. Ne unosite podatke člana porodice u identifikaciona polja zaposlenika.
3. Kao osnov posebnog odnosa odaberite **Član uže porodice povezanog lica**.
4. U polju za povezano lice pretražite i izaberite tačan postojeći zapis.
5. Provjerite automatski popunjene vrijednosti ispod. U trenutnoj verziji su zaključane za ovu kategoriju.
6. Unesite period, sačuvajte i organizujte verifikaciju.

| Automatski popunjeno polje | Vrijednost u trenutnoj verziji |
|---|---|
| Identifikovani zaposlenik | NE |
| Povezano lice sa Bankom | DA |
| U posebnom odnosu sa Bankom | NE |
| Poseban ugovor | NE |
| Malus & Clawback | NE |
| Nema članova porodice | DA |

Ako promijenite osnov posebnog odnosa u neku drugu kategoriju, porodična veza se uklanja iz forme i navedene vrijednosti se resetuju. Prije spremanja provjerite sve ponovo. Ne birajte drugi osnov radi izbjegavanja validacije.

### 5.4. Stablo povezanosti

Na stranici **Fizička lica**, u dijelu **Stablo povezanosti**, odaberite ili pretražite lice. Prikaz će pokazati evidentirane veze za odabrano lice. Ako nema rezultata, prvo provjerite da li je veza pravilno sačuvana; prazan prikaz ne dokazuje da stvarni porodični odnosi ne postoje.

Primjer prikaza poslovnog odnosa (ilustracija, ne screenshot):

- Zaposlenik A
  - Član porodice A1
  - Član porodice A2

Svako lice ima svoj zapis i svoju identifikaciju. Isto lice ne treba ponavljati samo radi prikaza različitih odnosa.

### 5.5. Izmjena, isticanje i brisanje

- Olovkom uredite zapis, sačuvajte i provjerite status te po potrebi organizujte novu verifikaciju. Izmjena fizičkog lica vraća zapis u nacrt.
- Koristite filtre za lica kojima povezanost uskoro ističe ili je već istekla. Provjerite relevantni period; istek ne znači da je lice obrisano.
- Brisanje je trajno. Aplikacija neće dozvoliti uklanjanje lica ako bi time aktivni član uže porodice izgubio obaveznu vezu. Drugi povezani zapisi se ne brišu automatski. Za istek povezanosti koristite datum završetka, ako je to odgovarajuća poslovna radnja.

## 6. Verifikacija zapisa – princip četiri oka

Verifikacija je zaseban korak za pravna i fizička lica. Osoba koja je kreirala zapis ne može ga sama verifikovati. I autor i verifikator moraju imati odgovarajuću zajedničku poslovnu rolu (PL za pravna ili FL za fizička lica), a verifikator i pravo izmjene.

![Poslovni tok od unosa do verifikacije](images/business-guide/flow.png)

**Postupak za verifikatora:**

1. Otvorite odgovarajući registar i pronađite nacrt koji je kreirala druga osoba.
2. Provjerite identifikator, osnov, poslovne oznake, period i povezano lice ako postoji.
3. Ako su podaci ispravni, kliknite ikonicu potvrde i potvrdite radnju.
4. Provjerite status **Verificirano**. Ako podaci nisu ispravni, zatražite korekciju i ne potvrđujte netačan zapis.

| Status | Značenje |
|---|---|
| Nacrt | Zapis postoji, ali nije završen postupak poslovne verifikacije. |
| Verificirano | Zapis je potvrdio drugi ovlašteni korisnik. |
| Odbijeno / Neaktivno, ako je prikazano | Drugo stanje iz evidencije; provjerite kontekst, razlog i važenje. Vodič ne pretpostavlja da postoji posebna akcija odbijanja na svakoj formi. |

Ako ne možete verifikovati tuđi zapis, provjerite zajedničku rolu, pravo izmjene, stanje perioda i identitet autora. Administrator ne treba zaobilaziti pravilo četiri oka.

## 7. Excel uvoz i izvoz

Excel uvoz je namijenjen unosu više zapisa odjednom, posebno inicijalnom unosu pravnih/fizičkih lica i limita. Svaki modul ima vlastiti predložak i validaciju.

### 7.1. Priprema datoteke

1. Otvorite modul u koji želite uvesti podatke.
2. Kliknite **Preuzmi predložak** (naziv može zavisiti od odabranog jezika).
3. Otvorite preuzetu `.xlsx` datoteku i popunite redove koristeći aktuelna zaglavlja i ponuđene liste.
4. Ne preimenujte kolone, ne uklanjajte obavezna zaglavlja i ne koristite zastarjeli predložak. Identifikatore tretirajte kao tekst kako se ne bi izgubile vodeće nule ili nastao naučni zapis.
5. Pripremite samo zapise koje namjeravate uvesti. Prvo obezbijedite postojeće povezano lice za porodične veze i pravno lice za limit.
6. Za prazne opcione vrijednosti ostavite praznu ćeliju, a za obavezna DA/NE polja unesite ispravan izbor. Poštujte automatske porodične vrijednosti iz odjeljka 5.3.

### 7.2. Uvoz i tumačenje rezultata

![Kontrolisani Excel uvoz](images/business-guide/import.png)

1. Kliknite **Uvezi**, odaberite popunjeni `.xlsx` i sačekajte rezultat.
2. U rezultatu provjerite broj uspješnih i odbijenih redova. Moguće je da samo dio datoteke bude prihvaćen.
3. Ako su neke greške označene brojem reda ili kolonom, ispravite upravo te podatke.
4. Ako je ishod nejasan, prvo provjerite stanje u registru. Ponovo uvezite samo potrebne, ispravljene redove, a ne već prihvaćene.
5. Provjerite novokreirane zapise u registru i organizujte verifikaciju pravnih i fizičkih lica.

| Primjer problema | Rješenje |
|---|---|
| Nepoznato zaglavlje ili nedostaje kolona | Koristite najnoviji predložak istog modula. |
| Duplikat identifikatora | Pretražite postojeći zapis; ako je potreban ispravak, uredite postojeće lice. |
| Neispravan porezni broj ili klijent nije pronađen | Provjerite stvarni porezni i matični broj u odgovarajućem izvoru; ne izmišljajte podatke. |
| Nepoznata vrijednost šifrarnika | Odaberite aktivnu vrijednost s ponuđene liste. |
| Član porodice nema vezu ili ima nedozvoljene DA/NE vrijednosti | Uskladite vezu i fiksne vrijednosti s predloškom i pravilima odjeljka 5.3. |
| Period je zaključan | Uvoz nije dozvoljen; pratite postupak otključavanja. |

### 7.3. Izvoz

Kliknite **Izvezi** na željenom modulu i otvorite preuzetu datoteku. Provjerite obuhvat izvezenih podataka, nazive kolona, datum i identifikatore. Izvoz nije isto što i regulatorni izvještaj, čak i kada sadrži slične podatke. Datoteka može sadržavati lične ili povjerljive podatke: čuvajte je samo na odobrenom mjestu i dijelite s ovlaštenim kolegama.

## 8. Kapital

Kapital se vodi odvojeno od limita, kao vremenski važeća evidencija iznosa kapitala Banke. Podaci su važni za obračune i pregled limita.

### 8.1. Evidentiranje novog kapitala

1. Otvorite **Kapital** i pregledajte trenutno važeći kapital.
2. Kliknite **Novi kapital** kada evidentirate novu vrijednost.
3. Unesite osnovni, regulatorni i dopunski kapital u BAM i datum **Vrijedi do**.
4. Provjerite iznose i period prema potvrđenoj poslovnoj evidenciji. Svi iznosi su obavezni i nenegativni; maksimalno dvije decimale. Datum važenja ne može biti u prošlosti.
5. Kliknite **Sačuvaj**, provjerite aktivni kapital i historiju. Novi kapital se evidentira s datumom početka prema datumu obrade; provjerite prikazani period važenja.

### 8.2. Ispravka i historija

Koristite **Uredi kapital** za ispravku aktuelnog podatka. Sistem čuva ranije periode kapitala i audit promjena; ispravka aktuelnog kapitala mijenja taj zapis, dok nove vrijednosti evidentirane kao novi kapital zatvaraju prethodni aktivni period. Ne unesite novi iznos samo zato što je prethodni prikaz nejasan – provjerite tip radnje i datum.

Na stranici **Kapital** možete pregledati ranije zapise i u dijelu **Kapital na datum** odabrati datum za pregled važećih iznosa. **Izvezi** preuzima kapital za tekuće i ranije evidentirane periode. Ako kapital nije evidentiran za relevantni datum, prije korištenja finansijskog rezultata zatražite provjeru od odgovornog sektora.

## 9. Limiti

### 9.1. Kreiranje limita

1. Otvorite **Limiti** i kliknite **Novi zapis**.
2. U polju pravnog lica otvorite listu; pretragu suzite nazivom ili identifikatorom i odaberite odgovarajući zapis.
3. Odaberite tip limita iz šifrarnika.
4. Unesite odobreni limit, maksimalnu očekivanu utilizaciju, a po potrebi rok očekivane utilizacije i komentar, prema potvrđenoj poslovnoj odluci.
5. Provjerite iznose. Negativne vrijednosti nisu dozvoljene.
6. Kliknite **Sačuvaj**. Provjerite prikaz limita, pravnog lica i iznosa vezanog kapitala.

| Polje | Značenje |
|---|---|
| Pravno lice | Postojeći zapis u registru pravnih lica (obavezno). |
| Tip limita | Poslovna vrsta odabranog limita (obavezno). |
| Odobreni limit | Odobreni novčani iznos. |
| Maksimalna očekivana utilizacija | Očekivani maksimalni iznos korištenja. |
| Rok očekivane utilizacije | Datum prema poslovnoj odluci, kada je primjenjiv. |
| Komentar | Dodatno obrazloženje. |
| Osnovni i regulatorni kapital | Podaci iz evidencije kapitala; ne održavaju se kao nezavisni iznosi unutar svakog limita. |

### 9.2. Održavanje i razmjena

Olovkom uredite postojeći limit. Brisanje zahtijeva potvrdu i trajno uklanja zapis. Za Excel uvoz koristite predložak modula Limiti, ne predložak pravnih lica. Ako se referencirano lice ili tip limita ne može pronaći, provjerite da je prethodno evidentirano i dostupno. Izvoz se koristi za pregled i poslovnu kontrolu limita.

## 10. Regulatorno izvještavanje

Registar omogućava rad s izvještajima koristeći postojeću evidenciju lica i odgovarajuće bankovne finansijske izvore. Uspješno generisanje ne zamjenjuje provjeru tačnosti, potpunosti i poslovnu potvrdu izvještaja prije regulatorne upotrebe.

### 10.1. Vrste izvještaja

| Vrsta | Namjena | Izbor perioda |
|---|---|---|
| Dnevni | Interni prikaz finansijskih podataka za dozvoljeni dnevni presjek, po partiji. | Aplikacija određuje izvještajni datum prema kalendaru i dostupnosti izvora. |
| Mjesečni | Interni mjesečni izvještaj po partiji, na osnovu dostupnog zatvorenog mjesečnog presjeka. | Odaberite dostupni izvještajni mjesec. |
| FBA | Zaseban mjesečni izvještaj po klijentu, namijenjen regulatornoj provjeri i daljnjoj obradi prema proceduri Banke. | Odaberite dostupni izvještajni mjesec. |

FinRep je bankovni izvor podataka, a nije dodatno dugme za generisanje četvrtog izvještaja na ekranu. Dugmad za generisanje dostupna su korisniku s odgovarajućim pravom (u standardnoj postavci Kapital). Za preuzimanje finansijskih podataka potrebna su odgovarajuća prava pregleda i izvoza.

### 10.2. Generisanje dnevnog izvještaja

1. Otvorite **Regulatorno izvještavanje** i kliknite **Generiši dnevni**.
2. Sačekajte rezultat. Generisanje zavisi od bankovnog kalendara i spremnosti podataka. Ne može se proizvoljno odabrati prethodni datum na ovom ekranu.
3. Kada dobijete potvrdu, pronađite izvještaj u arhivi i provjerite datum na koji se odnosi.
4. Preuzmite datoteku i provedite poslovnu kontrolu.

Ako kalendar ne dozvoljava generisanje ili podaci nisu dostupni, nemojte pokušati zaobići taj uslov. Provjerite termin s odgovornim timom i pokušajte kada izvor bude spreman.

### 10.3. Mjesečni i FBA izvještaj

1. Odaberite **Izvještajni mjesec** s ponuđene liste. Lista prikazuje dostupne mjesečne presjeke.
2. Kliknite **Generiši mjesečni** za interni izvještaj ili **Generiši FBA izvještaj** za FBA format.
3. Sačekajte završetak obrade i provjerite poruku o rezultatu.
4. U arhivi pronađite tačnu vrstu i datum izvještaja. Kliknite **Preuzmi**.
5. Provjerite da izvještaj uključuje odgovarajuća lica i iznose te da je mapiranje usklađeno sa poslovnom specifikacijom.

![Tok generisanja i kontrole izvještaja](images/business-guide/report.png)

### 10.4. Arhiva i tumačenje rezultata

Arhiva prikazuje vrstu izvještaja, izvještajni datum, broj klijenata, broj prekoračenja, ukupnu izloženost u BAM i vrijeme kreiranja. Izvještajni datum nije isto što i datum kreiranja.

Ako aplikacija javi **Izvještaj je sačuvan**, a preuzimanje nije pokrenuto, koristite **Preuzmi** uz taj zapis. Ne generišite ponovo samo zato što preuzimanje nije uspjelo.

| Situacija | Kako postupiti |
|---|---|
| Izvještaj pokriva manje lica od Registra | Provjerite upozorenje o pokrivenosti, identifikatore, dostupni presjek i mapirane stavke. Ne smatrajte automatski nepokrivena lica licima bez izloženosti. |
| Izloženost 0 | Provjerite da je izvor dostupan i da je lice obuhvaćeno prema pravilima izvještaja. Nula nije dokaz da je sve ispravno mapirano. |
| Prazan DPD | Izvor nema dostupnu vrijednost za tog klijenta; prazno nije isto što i nula dana kašnjenja. |
| FBA ID / ID za nerezidenta | Provjerite identifikacioni broj, ne koristite pasoš kao zamjenu za FBA ID u izvještaju. |
| Nema dostupnih mjesečnih presjeka | Provjerite dostupnost nakon zatvaranja mjeseca; ne birajte drugi period radi zaobilaženja greške. |
| Bankovni izvor nije moguće pročitati / upit je istekao | Sačuvajte referencu za podršku, vrstu i period izvještaja. Pokušajte kasnije prema uputi podrške; ne tumačite grešku kao izloženost 0. |

### 10.5. Izvoz podataka o klijentima

U istom modulu postoji dio **Izvoz podataka o klijentima**. Odaberite **Svi klijenti** ili unesite traženi porezni broj/FBA ID i kliknite **Preuzmi klijenta**. Provjerite identifikator i rezultate. Ovaj izvoz je odvojen od arhiviranog regulatornog izvještaja.

### 10.6. Poslovna kontrola prije korištenja izvještaja

- Provjerite vrstu izvještaja i izvještajni datum.
- Uporedite relevantna lica s potvrđenom evidencijom i provjerite pokrivenost.
- Provjerite da su iznosi, prekoračenja, valute i relevantne finansijske stavke usklađeni s odobrenim izvorima i mapiranjem.
- Provjerite upozorenja, nedostajuće vrijednosti, DPD i moguće duplikate.
- Ako postoje odstupanja, izvještaj nemojte koristiti za regulatornu predaju dok ih odgovorni sektor ne razriješi.

## 11. Notifikacije

1. Otvorite zvono u zaglavlju ili stranicu **Notifikacije**.
2. Odaberite prikaz svih ili nepročitanih obavijesti.
3. Pročitajte naslov, sadržaj i vrijeme. Ako je dostupna povezana akcija, otvorite je.
4. Kliknite **Označi kao pročitano** kada pregledate obavijest.

Notifikacije u aplikaciji mogu biti vezane za poslovne događaje i zahtjeve. Evidentirana obavijest u aplikaciji nije dokaz da je e-mail dostavljen. Pravila HR e-mail obavijesti zavise od aktuelne konfiguracije i odobrenih primalaca.

## 12. Upravljanje periodom

Zaključavanje perioda štiti podatke od nenamjernih promjena tokom kontrolnog ili izvještajnog procesa. Nije isto što i dostupnost dnevnog bankovnog kalendara.

### 12.1. Kada je period otvoren

Korisnik s odgovarajućim pravima može unositi, uređivati, brisati, verifikovati ili uvoziti zapise u modulima na koje se kontrola perioda odnosi.

### 12.2. Kada je period zaključan

Pregled i odobreni izvoz ostaju dostupni prema pravima, ali su zaštićene radnje izmjene blokirane. Ako postoji opravdana potreba za promjenom:

1. Obratite se odgovornom vlasniku perioda. Ako imate pristup odgovarajućoj funkciji zahtjeva, otvorite **Upravljanje periodom**.
2. Unesite jasan razlog zahtjeva za otključavanje i pošaljite zahtjev, ako vam je ta radnja dostupna.
3. Pratite status i dostavite traženu dopunu prema uputi odgovorne osobe.
4. Prije izmjene provjerite da je period stvarno otvoren.

### 12.3. Za ovlaštene korisnike perioda

- **Zaključaj period / Otključaj period** mijenja stanje perioda. Provjerite rezultat nakon radnje.
- Pregledajte zahtjeve, poslovni razlog i status. Možete odobriti/otključati, odbiti ili tražiti dopunu prema pravima; napišite obrazloženje kada ga forma traži.
- Prije zaključavanja provjerite jesu li završeni potrebni unosi, verifikacije i kontrole. Nakon odobrene korekcije zaključajte period prema poslovnoj proceduri.

Ako stanje perioda nije dostupno, aplikacija može onemogućiti izmjene dok se stanje ne provjeri. Osvježite prikaz, a kod ponavljanja problema kontaktirajte podršku.

## 13. Poslovna administracija

Ovaj dio je namijenjen ovlaštenim administratorima. Ne dodjeljujte pristup svim modulima ako korisniku treba samo određena poslovna radnja.

### 13.1. Korisnici i zahtjevi za pristup

1. Otvorite **Korisnici** i pronađite odgovarajući službeni identitet.
2. Provjerite aktivnost korisnika i trenutne role. Dodajte ili uklonite samo poslovno odobrene role.
3. Na stranici **Zahtjevi za role** pregledajte pristigle zahtjeve, potrebne role i obrazloženje.
4. Odobrite ili odbijte zahtjev i po potrebi navedite napomenu. Provjerite novi status.
5. Potvrdite da korisnik ima očekivana prava; ako ih ne vidi, neka osvježi sesiju i provjeri profil.

Promjena e-mail adrese ne znači automatsku promjenu centralnog identiteta korisnika. Nemojte dodjeljivati pristup pogrešnom ili duplom korisničkom računu. Nije dozvoljeno ukloniti vlastiti ili posljednji aktivni administratorski pristup na način koji bi onemogućio administraciju.

### 13.2. Katalog rola

Ako imate pravo upravljanja katalogom, otvorite odgovarajuću rolu, pregledajte dozvole po modulu i provjerite kome se dodjeljuje. Promjena dozvola može uticati na sve korisnike te role. Prije izmjene ili uklanjanja role usaglasite poslovni razlog, provjerite postojeće korisnike i po potrebi izvršite kontrolisani prenos dodjela. Zadržite najmanji potreban pristup.

### 13.3. Šifrarnici

Šifrarnici održavaju standardne vrijednosti kao što su osnov povezanosti, osnov posebnog odnosa, tip limita i lokalizovani nazivi.

1. Otvorite **Šifrarnici** i odaberite odgovarajuću kategoriju.
2. Pregledajte postojeće vrijednosti, šifre, nazive, opis i aktivnost.
3. Dodajte ili uredite vrijednost samo na osnovu usaglašenog poslovnog zahtjeva. Aktivne vrijednosti mogu se birati u formama.
4. Ako vrijednost više ne treba nuditi za nove unose, razmotrite deaktivaciju umjesto brisanja. Aplikacija provjerava postojeće zavisnosti; ne uklanjajte vrijednost koja se koristi bez dogovora.
5. Za grupni unos šifrarnika koristite njegov **CSV predložak** i pregled iz rezultata uvoza. Potvrdite prihvatljive redove tek nakon kontrole. CSV šifrarnika nije Excel uvoz poslovnih lica.

Promjena šifre, klasifikacije ili prevoda može uticati na unos, Excel predloške i izvještavanje. Upravljanje jezikom i tekstovima (LANGUAGES i LANGUAGE_PACKS) prepustite ovlaštenom održavanju; nakon izmjene provjerite prikaz na relevantnom jeziku.

### 13.4. Audit evidencija

Audit evidencija omogućava ovlaštenom korisniku da vidi ko je, kada i u kojem području izvršio radnju. Pretražite relevantni događaj i kliknite **Detalji** kako biste pregledali dostupne stare i nove vrijednosti. Kreiranje, izmjena i brisanje se razlikuju u prikazu. Audit je namijenjen kontroli, nije ekran za ispravku podataka. Podaci mogu biti povjerljivi; ne izvozite/dijelite ih bez poslovnog odobrenja.

### 13.5. Novosti u verziji

Na stranici **Novosti u verziji** pratite promjene instalirane verzije. Prije ponovnog testiranja otvorenih zahtjeva provjerite da je odgovarajuća verzija postavljena. Korisnički vodič u aplikaciji također pruža brzu pomoć prema dostupnim modulima.

## 14. Najčešća pitanja i podrška

| Pitanje / situacija | Odgovor |
|---|---|
| Nemam dugme za novi zapis ili verifikaciju. | Provjerite rolu i dozvole; za verifikaciju trebate drugog autora, zajedničku rolu i pravo izmjene. Provjerite i stanje perioda. |
| Vidim lice, ali ga ne mogu urediti. | Potrebna je odgovarajuća rola i otvoren period. Ako su uslovi ispunjeni, pošaljite referencu greške. |
| Datum do nije poznat. | Ostavite ga praznim. Datum od je obavezan. |
| Lice je već evidentirano. | Pretražite postojeći zapis i po potrebi ga uredite. Ne kreirajte duplikat. |
| Imam lice bez JMBG-a ili FBA ID-a. | Trenutna validacija zavisi od rezidentnosti. Ne unosite privremene izmišljene brojeve; zatražite poslovnu uputu. |
| Ne mogu sačuvati zaposlenika koji nije identificiran. | Trenutna verzija zahtijeva DA za kategorije van uže porodice. Promjena tog pravila je u postupku usaglašavanja. |
| Član porodice ima automatske vrijednosti koje ne mogu izmijeniti. | To je trenutno pravilo za kategoriju uže porodice. Provjerite osnov i povezano lice; ne birajte drugi osnov samo radi izmjene vrijednosti. |
| Mogu li evidentirati više osnova povezanosti na isto lice? | Trenutno jedan osnov po zapisu. Poslovni zahtjev za višestruke osnove još nije usaglašen. |
| Izvještaj se ne generiše. | Provjerite prava, dostupnost presjeka/kalendara i poruku o grešci. Sačuvajte referencu za podršku. |
| Je li izvještaj automatski poslan regulatoru? | Generisanje i preuzimanje datoteke nisu automatska regulatorna predaja. Pratite važeću poslovnu proceduru. |
| Kako provjeriti šta se mijenjalo? | Ovlašteni korisnik pregleda audit evidenciju i detalje promjene. |

### Prijava problema

U službenom kanalu podrške navedite:

- okruženje (UAT ili PROD) i verziju, ako je poznata;
- modul i radnju (npr. Fizička lica – Uredi, ili FBA – novembar);
- datum i približno vrijeme događaja;
- očekivani rezultat, stvarni rezultat i tačnu poruku;
- referencu za podršku, ako je prikazana;
- korake za reprodukciju i screenshot samo s maskiranim/sintetičkim podacima.

Ne šaljite JMBG, pasoš, podatke o klijentu, finansijske iznose koji nisu potrebni za dijagnostiku, lozinku ili token u neodobrenom komunikacijskom kanalu. Ako problem zahtijeva pregled konkretnih podataka, koristite odobrenu proceduru i kanal Banke.

## 15. Kontrolne liste za poslovne korisnike

### Prije inicijalnog uvoza

- [ ] Poslovni administrator i korisničke role su definisani.
- [ ] Podaci su odobreni i očišćeni od duplikata.
- [ ] Koristi se najnoviji predložak odgovarajućeg modula.
- [ ] Identifikatori i šifre su provjereni; povezana lica postoje.
- [ ] Okruženje i period odgovaraju namjeni uvoza.
- [ ] Rezultat uvoza je pregledan; greške su ispravljene.
- [ ] Dogovorena je verifikacija od strane drugog ovlaštenog korisnika.

### Prije verifikacije

- [ ] Autor zapisa je druga osoba s odgovarajućom zajedničkom rolom.
- [ ] Identitet, osnov, poslovna polja i datumi su provjereni.
- [ ] Porodične veze ili nerezidentni identifikatori su usklađeni.
- [ ] Status nakon potvrde je provjeren.

### Prije korištenja regulatornog izvještaja

- [ ] Odgovarajuća vrsta izvještaja i presjek su odabrani.
- [ ] Izvještaj je sačuvan i preuzet iz odgovarajućeg arhivskog zapisa.
- [ ] Provjerena je pokrivenost lica, izloženost, prekoračenja i relevantne stavke.
- [ ] Upozorenja i nedostajući podaci su razriješeni s poslovnim vlasnikom.
- [ ] Izvještaj je pregledan prema važećoj proceduri, prije regulatorne upotrebe.

## 16. Funkcionalnosti u pripremi – nisu upute za trenutno korištenje

Sljedeće stavke su u procesu usaglašavanja i ne treba ih smatrati implementiranim funkcionalnostima:

- proširenje šifrarnika osnova posebnog odnosa (B2/B3/Employee, CEO/Exe i potvrda tačnih vrijednosti);
- izmjena obaveznosti i automatskog popunjavanja polja fizičkih lica za sve kategorije;
- evidentiranje više osnova povezanosti za isto lice i način prikaza u izvještajima;
- unos fizičkog lica bez JMBG-a, naknadna identifikacija i maskiranje/pristup JMBG-u;
- automatsko određivanje velike izloženosti prema zvanično potvrđenoj logici;
- integracija s HR aplikacijom Vineto, nakon zajedničkog definisanja razmjene podataka, pravila i odgovornosti.

Dok se pravila ne potvrde, koristite postojeća pravila aplikacije. Ako poslovni slučaj nije moguće ispravno evidentirati, obratite se vlasniku poslovnog procesa; ne koristite privremene ili netačne vrijednosti za zaobilaženje validacija.
